// Client for the Mortgage Journey API (.NET backend).
import type { Application } from '../data'
import { annuity } from './loan'

export type Status = 'Draft' | 'ReadyForOffers' | 'OffersGenerated' | 'Submitted'
export type Step = 'personal-info' | 'employment' | 'financial-info' | 'property' | 'offers' | 'comparison' | 'recommendation' | 'review'

export type PersonalInfo = { firstName: string | null; lastName: string | null; birthDate: string | null; email: string | null; phone: string | null; maritalStatus: string | null; dependants: number | null }
export type EmploymentInfo = { employmentType: string | null; monthlyNetIncome: number | null; otherMonthlyIncome: number | null }
export type FinancialInfo = { existingLoanPayments: number | null; creditCardLimits: number | null }
export type PropertyInfo = { propertyType: string | null; location: string | null; propertyPrice: number | null; downPayment: number | null }

export type ApiOffer = { bankName: string; interestRate: number; monthlyPayment: number; totalRepayment: number; loanAmount: number; loanTermYears: number }
export type Recommendation = { bankName: string; score: number; reasonCodes: string[]; explanation?: string }

export type ApplicationResponse = {
  id: string
  currentStep: Step
  status: Status
  personalInfo: PersonalInfo
  employmentInfo: EmploymentInfo
  financialInfo: FinancialInfo
  propertyInfo: PropertyInfo
  offers: ApiOffer[]
  recommendation: Recommendation | null
}

export type Issue = { code: string; field: string; message: string }
export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string, public issues: Issue[] = []) {
    super(message)
  }
}

export type Sections = { personalInfo: PersonalInfo; employmentInfo: EmploymentInfo; financialInfo: FinancialInfo; propertyInfo: PropertyInfo }
export type SectionPath = 'personal-info' | 'employment' | 'financial-info' | 'property'
export const SECTION_PATH: Record<keyof Sections, SectionPath> = { personalInfo: 'personal-info', employmentInfo: 'employment', financialInfo: 'financial-info', propertyInfo: 'property' }

export type Simulation = { loanAmount: number; offers: ApiOffer[] }

export type ScenarioOffer = {
  id: string
  bankName: string
  propertyPrice: number
  downPayment: number
  loanAmount: number
  interestMargin: number
  referenceRate: number
  totalInterestRate: number
  loanPeriodYears: number
  monthlyPayment: number
  totalRepayment: number
  totalInterestCost: number
  isEligible: boolean
  conditions: string[]
}

export type ScenarioOffersResponse = {
  scenarioId: string
  isIndicativeSimulation: boolean
  disclosure: string
  offers: ScenarioOffer[]
}

export async function askCopilot(message: string, language: string, applicationId?: string) {
  const response = await fetch(`${apiBaseUrl()}/api/copilot/interactions`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(getApiToken() ? { Authorization: `Bearer ${getApiToken()}` } : {}) },
    body: JSON.stringify({ capability: 'mortgage.guidance', message, language, applicationId }),
  })
  if (!response.ok) {
    const error = await response.json().catch(() => ({}))
    throw new ApiError(response.status, error.code ?? 'COPILOT_FAILED', error.message ?? 'Copilot request failed.', error.issues ?? [])
  }
  return (await response.json()) as { message: string }
}

const apiBaseUrl = () => (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')

export async function createScenarioOffers(application: Application): Promise<ScenarioOffersResponse> {
  const response = await fetch(`${apiBaseUrl()}/api/scenarios`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      propertyPrice: application.kinnisvara_ostu_muugi_hind,
      downPayment: application.omafinantseering,
      loanPeriodYears: application.laenu_tahtaeg_aastates,
      monthlyNetIncome: application.igakuine_netosissetulek,
      existingLoanPayments: application.praegused_laenumaksed,
      otherMonthlyIncome: application.muu_sissetulek,
    }),
  })

  if (!response.ok) {
    const error = await response.json().catch(() => ({}))
    throw new ApiError(response.status, error.code ?? 'SCENARIO_CREATE_FAILED', error.message ?? 'Unable to create mortgage scenario.', error.issues ?? [])
  }

  const scenario = (await response.json()) as { id: string }
  const offersResponse = await fetch(`${apiBaseUrl()}/api/scenarios/${scenario.id}/offers`, { method: 'POST' })
  if (!offersResponse.ok) {
    const error = await offersResponse.json().catch(() => ({}))
    throw new ApiError(offersResponse.status, error.code ?? 'OFFERS_GENERATION_FAILED', error.message ?? 'Unable to generate mortgage offers.', error.issues ?? [])
  }

  return (await offersResponse.json()) as ScenarioOffersResponse
}

export async function generateApplicationOffers(applicationId: string): Promise<ScenarioOffer[]> {
  const response = await fetch(`${apiBaseUrl()}/api/applications/${applicationId}/offers`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${getApiToken()}` },
  })
  if (!response.ok) {
    const error = await response.json().catch(() => ({}))
    throw new ApiError(response.status, error.code ?? 'APPLICATION_OFFERS_FAILED', error.message ?? 'Unable to generate application offers.', error.issues ?? [])
  }
  return (await response.json()) as ScenarioOffer[]
}

export async function selectAndSubmitApplication(applicationId: string, offerId: string): Promise<void> {
  const headers = { 'Content-Type': 'application/json', Authorization: `Bearer ${getApiToken()}` }
  const selectResponse = await fetch(`${apiBaseUrl()}/api/applications/${applicationId}/selected-offer`, {
    method: 'PUT',
    headers,
    body: JSON.stringify({ offerId }),
  })
  if (!selectResponse.ok) throw new ApiError(selectResponse.status, 'OFFER_SELECTION_FAILED', 'Unable to select the mortgage offer.')

  const submitResponse = await fetch(`${apiBaseUrl()}/api/applications/${applicationId}/submit`, {
    method: 'POST',
    headers,
    body: JSON.stringify({ confirmed: true, acknowledgeDocumentWarnings: true }),
  })
  if (!submitResponse.ok) {
    const error = await submitResponse.json().catch(() => ({}))
    throw new ApiError(submitResponse.status, error.code ?? 'APPLICATION_SUBMISSION_FAILED', error.message ?? 'Unable to submit the application.', error.issues ?? [])
  }

}

export const API_TOKEN_KEY = 'kl.apiToken'
export function getApiToken() { return localStorage.getItem(API_TOKEN_KEY) ?? '' }
export function setApiToken(token: string | null) {
  if (token) localStorage.setItem(API_TOKEN_KEY, token)
  else localStorage.removeItem(API_TOKEN_KEY)
}

export async function authenticateWithMockSmartId(userId: string) {
  const baseUrl = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
  const backendUserId = /^\d{11}$/.test(userId) ? 'test-user-a' : userId
  const startRes = await fetch(`${baseUrl}/api/auth/mock-smart-id/start`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ userId: backendUserId }),
  })
  if (!startRes.ok) throw new ApiError(startRes.status, 'AUTH_START_FAILED', 'Unable to start mock authentication.')
  const challenge = (await startRes.json()) as { challengeId: string }
  const confirmRes = await fetch(`${baseUrl}/api/auth/mock-smart-id/confirm`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ challengeId: challenge.challengeId }),
  })
  if (!confirmRes.ok) throw new ApiError(confirmRes.status, 'AUTH_CONFIRM_FAILED', 'Unable to confirm mock authentication.')
  const token = (await confirmRes.json()) as { accessToken?: string }
  if (!token.accessToken) throw new ApiError(500, 'AUTH_TOKEN_MISSING', 'Authentication succeeded but no access token was returned.')
  setApiToken(token.accessToken)
  return token.accessToken
}

export interface MortgageApi {
  kind: 'http' | 'mock'
  create(): Promise<ApplicationResponse>
  get(id: string): Promise<ApplicationResponse>
  update(id: string, section: SectionPath, body: object): Promise<ApplicationResponse>
  missingFields(id: string): Promise<string[]>
  validation(id: string): Promise<Issue[]>
  generateOffers(id: string): Promise<ApiOffer[]>
  recommendation(id: string): Promise<Recommendation>
  simulate(id: string, body: { propertyPrice?: number; downPayment?: number; loanTermYears?: number }): Promise<Simulation>
  submit(id: string): Promise<ApplicationResponse>
}

// ---------- mapping between the UI model and the API sections ----------

const known = (a: Application, k: string) => (a.teada ?? []).includes(k)
const v = <T,>(a: Application, k: string, val: T): T | null => (known(a, k) ? val : null)

export function toApiSections(a: Application): Sections {
  const [firstName, ...rest] = a.nimi.split(' ')
  return {
    personalInfo: { firstName: v(a, 'eesnimi', firstName), lastName: v(a, 'perenimi', rest.join(' ')), birthDate: v(a, 'synniaeg', a.synniaeg), email: v(a, 'email', a.email), phone: v(a, 'telefon', a.telefon), maritalStatus: v(a, 'perekonnaseis', a.perekonnaseis), dependants: v(a, 'ulalpeetavate_arv', a.ulalpeetavate_arv) },
    employmentInfo: { employmentType: v(a, 'toosuhe', a.toosuhe), monthlyNetIncome: v(a, 'igakuine_netosissetulek', a.igakuine_netosissetulek), otherMonthlyIncome: v(a, 'muu_sissetulek', a.muu_sissetulek) },
    financialInfo: { existingLoanPayments: v(a, 'praegused_laenumaksed', a.praegused_laenumaksed), creditCardLimits: v(a, 'krediitkaardi_limiidid', a.krediitkaardi_limiidid) },
    propertyInfo: { propertyType: v(a, 'kinnisvara_tyyp', a.kinnisvara_tyyp), location: v(a, 'asukoht', a.asukoht), propertyPrice: v(a, 'kinnisvara_ostu_muugi_hind', a.kinnisvara_ostu_muugi_hind), downPayment: v(a, 'omafinantseering', a.omafinantseering) },
  }
}

// Which sections changed between two UI states – only those get a PUT
export function changedSections(before: Application, after: Application): (keyof Sections)[] {
  const a = toApiSections(before)
  const b = toApiSections(after)
  return (Object.keys(b) as (keyof Sections)[]).filter((k) => JSON.stringify(a[k]) !== JSON.stringify(b[k]))
}

// ---------- HTTP implementation ----------

export function httpApi(baseUrl: string): MortgageApi {
  const call = async <T,>(method: string, path: string, body?: object): Promise<T> => {
    const token = getApiToken()
    const headers: Record<string, string> = {}
    if (body) headers['Content-Type'] = 'application/json'
    if (token) headers.Authorization = `Bearer ${token}`

    const res = await fetch(`${baseUrl}/api/applications${path}`, { method, headers: Object.keys(headers).length ? headers : undefined, body: body ? JSON.stringify(body) : undefined })
    if (!res.ok) {
      const e = await res.json().catch(() => ({}))
      throw new ApiError(res.status, e.code ?? 'error', e.message ?? res.statusText, e.issues ?? [])
    }
    return res.status === 204 ? (undefined as T) : res.json()
  }
  const list = <T,>(r: unknown, key: string): T[] => (Array.isArray(r) ? r : ((r as Record<string, T[]>)?.[key] ?? []))
  return {
    kind: 'http',
    create: () => call('POST', ''),
    get: (id) => call('GET', `/${id}`),
    update: (id, s, body) => call('PUT', `/${id}/${s}`, body),
    missingFields: async (id) => list<string>(await call('GET', `/${id}/missing-fields`), 'missingFields'),
    validation: async (id) => list<Issue>(await call('GET', `/${id}/validation`), 'issues'),
    generateOffers: async (id) => list<ApiOffer>(await call('POST', `/${id}/offers`), 'offers'),
    recommendation: (id) => call('GET', `/${id}/recommendation`),
    simulate: (id, body) => call('POST', `/${id}/simulate`, body),
    submit: (id) => call('POST', `/${id}/submit`),
  }
}

// ---------- In-browser mock with the same rules ----------

const REFERENCE_RATE = 3.5
const MOCK_BANKS = [
  { bankName: 'Pank A', spread: 0.55 },
  { bankName: 'Pank B', spread: 0.4 },
  { bankName: 'Pank C', spread: 0.75 },
]
const REQUIRED: [keyof Sections, string][] = [
  ['personalInfo', 'firstName'], ['personalInfo', 'lastName'], ['personalInfo', 'birthDate'], ['personalInfo', 'email'], ['personalInfo', 'phone'], ['personalInfo', 'maritalStatus'],
  ['employmentInfo', 'employmentType'], ['employmentInfo', 'monthlyNetIncome'],
  ['financialInfo', 'existingLoanPayments'],
  ['propertyInfo', 'propertyType'], ['propertyInfo', 'location'], ['propertyInfo', 'propertyPrice'], ['propertyInfo', 'downPayment'],
]
export const REQUIRED_COUNT = REQUIRED.length // 13, same as the backend

const STEP_OF: Record<keyof Sections, Step> = { personalInfo: 'personal-info', employmentInfo: 'employment', financialInfo: 'financial-info', propertyInfo: 'property' }
const TERM_YEARS = 30

function offersFor(price: number, down: number, years = TERM_YEARS): ApiOffer[] {
  const loanAmount = Math.max(0, price - down)
  return MOCK_BANKS.map((b) => {
    const interestRate = +(REFERENCE_RATE + b.spread).toFixed(2)
    const monthlyPayment = +annuity(loanAmount, interestRate, years).toFixed(2)
    return { bankName: b.bankName, interestRate, monthlyPayment, totalRepayment: +(monthlyPayment * years * 12).toFixed(2), loanAmount, loanTermYears: years }
  })
}

// Weighted score: interest 40 %, monthly payment 30 %, total repayment 30 % (lower is better)
export function recommend(offers: ApiOffer[]): Recommendation {
  const norm = (k: 'interestRate' | 'monthlyPayment' | 'totalRepayment', o: ApiOffer) => {
    const vals = offers.map((x) => x[k])
    const [lo, hi] = [Math.min(...vals), Math.max(...vals)]
    return hi === lo ? 1 : 1 - (o[k] - lo) / (hi - lo)
  }
  const scored = offers.map((o) => ({ o, score: 0.4 * norm('interestRate', o) + 0.3 * norm('monthlyPayment', o) + 0.3 * norm('totalRepayment', o) }))
  const best = scored.sort((a, b) => b.score - a.score)[0]
  const min = (k: 'interestRate' | 'monthlyPayment' | 'totalRepayment') => best.o[k] === Math.min(...offers.map((x) => x[k]))
  const reasonCodes = [min('interestRate') && 'LOWEST_INTEREST_RATE', min('monthlyPayment') && 'LOWEST_MONTHLY_PAYMENT', min('totalRepayment') && 'LOWEST_TOTAL_REPAYMENT'].filter(Boolean) as string[]
  return { bankName: best.o.bankName, score: +(best.score * 100).toFixed(1), reasonCodes }
}

export function createMockApi(): MortgageApi {
  const store = new Map<string, ApplicationResponse>()
  const empty = (): Sections => ({
    personalInfo: { firstName: null, lastName: null, birthDate: null, email: null, phone: null, maritalStatus: null, dependants: null },
    employmentInfo: { employmentType: null, monthlyNetIncome: null, otherMonthlyIncome: null },
    financialInfo: { existingLoanPayments: null, creditCardLimits: null },
    propertyInfo: { propertyType: null, location: null, propertyPrice: null, downPayment: null },
  })
  const missing = (r: ApplicationResponse) => REQUIRED.filter(([s, f]) => (r[s] as Record<string, unknown>)[f] == null).map(([s, f]) => `${s}.${f}`)
  const issues = (r: ApplicationResponse): Issue[] => {
    const out: Issue[] = []
    const { propertyPrice: p, downPayment: d } = r.propertyInfo
    if (p != null && d != null && d < p * 0.15) out.push({ code: 'DOWN_PAYMENT_TOO_LOW', field: 'propertyInfo.downPayment', message: 'Down payment must be at least 15% of property price.' })
    if (p != null && d != null && d >= p) out.push({ code: 'DOWN_PAYMENT_EXCEEDS_PRICE', field: 'propertyInfo.downPayment', message: 'Down payment must be lower than property price.' })
    return out
  }
  const refresh = (r: ApplicationResponse) => {
    if (r.status === 'Submitted') return r
    const m = missing(r)
    const ready = m.length === 0 && issues(r).length === 0
    if (!ready) {
      r.status = 'Draft'
      r.offers = []
      r.recommendation = null
      r.currentStep = m.length ? STEP_OF[m[0].split('.')[0] as keyof Sections] : 'property'
    } else if (r.status === 'Draft') {
      r.status = 'ReadyForOffers'
      r.currentStep = 'offers'
    }
    return r
  }
  const get = (id: string) => {
    const r = store.get(id)
    if (!r) throw new ApiError(404, 'APPLICATION_NOT_FOUND', 'Application not found.')
    return r
  }
  const later = <T,>(x: T) => new Promise<T>((res) => setTimeout(() => res(structuredClone(x)), 120))

  return {
    kind: 'mock',
    create: () => {
      const id = crypto.randomUUID()
      const r: ApplicationResponse = { id, currentStep: 'personal-info', status: 'Draft', ...empty(), offers: [], recommendation: null }
      store.set(id, r)
      return later(r)
    },
    get: async (id) => later(get(id)),
    update: async (id, section, body) => {
      const r = get(id)
      if (r.status === 'Submitted') throw new ApiError(409, 'APPLICATION_SUBMITTED', 'Submitted applications cannot be changed.')
      const key = (Object.keys(SECTION_PATH) as (keyof Sections)[]).find((k) => SECTION_PATH[k] === section)!
      Object.assign(r[key], body)
      if (r.status === 'OffersGenerated') r.status = 'Draft'
      return later(refresh(r))
    },
    missingFields: async (id) => later(missing(get(id))),
    validation: async (id) => later(issues(get(id))),
    generateOffers: async (id) => {
      const r = refresh(get(id))
      if (r.status === 'Draft') throw new ApiError(422, 'APPLICATION_INCOMPLETE', 'Application is not ready for offers.', issues(r))
      r.offers = offersFor(r.propertyInfo.propertyPrice!, r.propertyInfo.downPayment!)
      r.recommendation = recommend(r.offers)
      r.status = 'OffersGenerated'
      r.currentStep = 'comparison'
      return later(r.offers)
    },
    recommendation: async (id) => {
      const r = get(id)
      if (!r.recommendation) throw new ApiError(409, 'OFFERS_NOT_GENERATED', 'Offers have not been generated.')
      return later(r.recommendation)
    },
    // Does not touch stored data
    simulate: async (id, body) => {
      const r = get(id)
      const price = body.propertyPrice ?? r.propertyInfo.propertyPrice ?? 0
      const down = body.downPayment ?? r.propertyInfo.downPayment ?? 0
      return later({ loanAmount: Math.max(0, price - down), offers: offersFor(price, down, body.loanTermYears) })
    },
    submit: async (id) => {
      const r = get(id)
      if (r.status !== 'OffersGenerated') throw new ApiError(409, 'OFFERS_NOT_GENERATED', 'Generate offers before submitting.')
      r.status = 'Submitted'
      r.currentStep = 'review'
      return later(r)
    },
  }
}

const BASE = (import.meta.env.VITE_API_URL as string | undefined)?.replace(/\/$/, '')
export const api: MortgageApi = httpApi(BASE ?? 'http://localhost:5044')

export const REASON_TEXT: Record<string, string> = {
  LOWEST_INTEREST_RATE: 'madalaim intress',
  LOWEST_MONTHLY_PAYMENT: 'väikseim kuumakse',
  LOWEST_TOTAL_REPAYMENT: 'väikseim kogu tagasimakse',
}
