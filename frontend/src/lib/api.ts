// Client for the Mortgage Journey API (.NET backend).
// `httpApi` talks to the backend.
import type { Application } from '../data'
import { localizeBankCondition } from './serverMessages'

export type Status = 'Draft' | 'ReadyForOffers' | 'OffersGenerated' | 'Submitted'
export type Step = 'personal-info' | 'employment' | 'financial-info' | 'property' | 'offers' | 'comparison' | 'recommendation' | 'review'

export type PersonalInfo = { firstName: string | null; lastName: string | null; birthDate: string | null; email: string | null; phone: string | null; maritalStatus: string | null; dependants: number | null }
export type EmploymentInfo = { employmentType: string | null; monthlyNetIncome: number | null; otherMonthlyIncome: number | null }
export type FinancialInfo = { existingLoanPayments: number | null; creditCardLimits: number | null }
export type PropertyInfo = { propertyType: string | null; location: string | null; propertyPrice: number | null; downPayment: number | null }

export function displayBankName(name: string): string {
  const match = /^Bank ([ABC])(?: \(Simulated\))?$/i.exec(name)
  return match ? ({ A: 'Luminor', B: 'SEB', C: 'Swedbank' } as const)[match[1].toUpperCase() as 'A' | 'B' | 'C'] : name
}

export type Affordability = {
  isAssessmentComplete: boolean
  isWithinThresholds: boolean | null
  estimatedLtvPercentage: number | null
  ltvLimitPercentage: number
  dstiPercentage: number | null
  dstiLimitPercentage: number
  stressTestMonthlyMortgagePayment: number | null
  stressTestAnnualInterestRatePercentage: number | null
  maximumNewMortgageMonthlyPayment: number | null
  reasons: string[]
}
export type ApiOffer = {
  id?: string
  isEligible?: boolean
  conditions?: string[]
  bankName: string
  interestRate: number
  interestMargin?: number
  referenceRate?: number
  totalInterestCost?: number
  monthlyPayment: number
  totalRepayment: number
  loanAmount: number
  propertyPrice?: number
  downPayment?: number
  loanTermYears: number
  affordability?: Affordability
}
export const offerPassesChecks = (offer: ApiOffer) =>
  offer.isEligible !== false && offer.affordability?.isWithinThresholds !== false &&
  offer.affordability?.isAssessmentComplete !== false
export function translateAffordabilityReasons(offer: ApiOffer, locale: 'et' | 'en'): string[] {
  const value = offer.affordability
  const problems: string[] = []
  if (value?.dstiPercentage != null && value.dstiPercentage > value.dstiLimitPercentage)
    problems.push(locale === 'et'
      ? `Stressitesti järgi moodustavad laenumaksed ${value.dstiPercentage.toFixed(1)}% sissetulekust (piir ${value.dstiLimitPercentage}%).`
      : `Under the stress test, loan payments use ${value.dstiPercentage.toFixed(1)}% of income (limit ${value.dstiLimitPercentage}%).`)
  if (value?.estimatedLtvPercentage != null && value.estimatedLtvPercentage > value.ltvLimitPercentage)
    problems.push(locale === 'et'
      ? `Laenusumma moodustab ${value.estimatedLtvPercentage.toFixed(1)}% vara hinnast (piir ${value.ltvLimitPercentage}%).`
      : `The loan is ${value.estimatedLtvPercentage.toFixed(1)}% of the property price (limit ${value.ltvLimitPercentage}%).`)
  if (value?.isWithinThresholds === null)
    problems.push(locale === 'et' ? 'Maksevõime hindamiseks on andmeid puudu.' : 'Not enough data for an affordability assessment.')
  for (const condition of offer.conditions ?? []) {
    const minimum = /Minimum down payment is (\d+)\s*% of the property price\./i.exec(condition)
    if (minimum) {
      const fraction = Number(minimum[1]) / 100
      const required = offer.propertyPrice == null ? null : Math.ceil(offer.propertyPrice * fraction)
      const current = offer.downPayment
      const amount = (n: number) => n.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB') + ' €'
      problems.push(locale === 'et'
        ? `Selle näitliku panga tingimus on vähemalt ${minimum[1]}% sissemakse${required == null ? '.' : ` (${amount(required)}). Praegu on sissemakse ${current == null ? 'teadmata' : amount(current)}${current == null ? '.' : ` ja juurde oleks vaja ${amount(Math.max(0, required - current))}.`}`}`
        : `This simulated bank requires a minimum ${minimum[1]}% down payment${required == null ? '.' : ` (${amount(required)}). Current down payment is ${current == null ? 'unknown' : amount(current)}.`}`)
    } else {
      problems.push(localizeBankCondition(condition, locale))
    }
  }
  if (offer.isEligible === false && !problems.length)
    problems.push(locale === 'et' ? 'Panga näitlikud tingimused ei ole täidetud.' : 'The simulated bank conditions are not met.')
  return problems
}
export type Recommendation = { bankName: string; score: number; reasonCodes: string[]; explanation?: string }
export type TermExploration = {
  principal: number
  assumedAnnualRate: number
  options: { years: number; monthlyPayment: number; totalInterest: number; totalRepayment: number }[]
  disclosure: string
}
export async function compareEducationTerms(propertyPrice: number, downPayment: number,
  terms: number[]): Promise<TermExploration> {
  const base = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
  const response = await fetch(base + '/api/mortgage-education/term-comparison', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ propertyPrice, downPayment, terms }),
  })
  if (!response.ok) throw new Error('EDUCATIONAL_COMPARISON_UNAVAILABLE')
  return await response.json() as TermExploration
}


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
export type GuestScenarioInputs = {
  propertyPrice?: number; downPayment?: number; loanPeriodYears?: number
  monthlyNetIncome?: number; existingLoanPayments?: number; otherMonthlyIncome?: number
}
export type GuestSimulation = {
  baseline: ApiOffer[]; simulated: ApiOffer[]; isIndicativeSimulation: boolean
  alternatives?: { loanPeriodYears: number; offers: ApiOffer[] }[]
  inputs?: GuestScenarioInputs
  suggestedDownPayment?: number | null
}
type ScenarioOfferRaw = {
  bankName: string; id: string; totalInterestRate: number; interestMargin?: number; referenceRate?: number; totalInterestCost?: number; monthlyPayment: number
  totalRepayment: number; loanAmount: number; loanPeriodYears: number
  propertyPrice?: number; downPayment?: number
  isEligible: boolean; conditions?: string[]; affordability?: Affordability
}
function mapScenarioOffer(o: ScenarioOfferRaw): ApiOffer {
  return {
    id: o.id, bankName: displayBankName(o.bankName),
    interestRate: o.totalInterestRate, interestMargin: o.interestMargin, referenceRate: o.referenceRate,
    totalInterestCost: o.totalInterestCost, monthlyPayment: o.monthlyPayment,
    totalRepayment: o.totalRepayment, loanAmount: o.loanAmount,
    propertyPrice: o.propertyPrice, downPayment: o.downPayment,
    loanTermYears: o.loanPeriodYears, isEligible: o.isEligible,
    conditions: o.conditions ?? [], affordability: o.affordability,
  }
}
/** Fetch the current server-owned offer before making any contextual claims in chat. */
export async function getCurrentScenarioOffer(offerId: string): Promise<ApiOffer> {
  const scenarioId = localStorage.getItem('kl.scenarioId')
  if (!scenarioId) throw new ApiError(404, 'SCENARIO_MISSING', 'Current scenario was not found.')
  const baseUrl = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
  const response = await fetch(`${baseUrl}/api/scenarios/${encodeURIComponent(scenarioId)}`)
  if (!response.ok) throw new ApiError(response.status, 'SCENARIO_UNAVAILABLE', 'Current scenario is unavailable.')
  const details = await response.json() as { offers?: ScenarioOfferRaw[] }
  const matching = details.offers?.find(item => item.id.toLowerCase() === offerId.toLowerCase())
  if (!matching) throw new ApiError(404, 'OFFER_NOT_FOUND', 'This offer is no longer current.')
  return mapScenarioOffer(matching)
}

export async function simulateGuestScenario(overrides: {
  propertyPrice?: number; downPayment?: number; loanPeriodYears?: number
  monthlyNetIncome?: number; existingLoanPayments?: number; otherMonthlyIncome?: number
  termAlternatives?: number[]; targetMonthlyPayment?: number
}): Promise<GuestSimulation> {
  const id = localStorage.getItem('kl.scenarioId')
  if (!id) throw new ApiError(409, 'SCENARIO_MISSING', 'Calculate your offers first to compare a what-if scenario.')
  const baseUrl = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
  const response = await fetch(baseUrl + '/api/scenarios/' + encodeURIComponent(id) + '/simulate', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(overrides),
  })
  if (!response.ok) {
    const err = await response.json().catch(() => ({}))
    throw new ApiError(response.status, err.code ?? 'SIMULATION_FAILED', err.message ?? 'What-if simulation failed.', err.issues ?? [])
  }
  const json = await response.json() as {
    baseline: ScenarioOfferRaw[]; simulated: ScenarioOfferRaw[]
    isIndicativeSimulation: boolean
    alternatives?: { loanPeriodYears: number; offers: ScenarioOfferRaw[] }[]
    suggestedDownPayment?: number | null; inputs?: GuestScenarioInputs
  }
  return {
    baseline: json.baseline.map(mapScenarioOffer),
    simulated: json.simulated.map(mapScenarioOffer),
    isIndicativeSimulation: json.isIndicativeSimulation,
    alternatives: json.alternatives?.map((option) => ({
      loanPeriodYears: option.loanPeriodYears, offers: option.offers.map(mapScenarioOffer),
    })),
    suggestedDownPayment: json.suggestedDownPayment,
    inputs: json.inputs,
  }
}


export const API_TOKEN_KEY = 'kl.apiToken'
export function getApiToken() {
  const token = sessionStorage.getItem(API_TOKEN_KEY)
  if (token) return token
  // One-time migration of sessions created by previous demo versions.
  const legacy = localStorage.getItem(API_TOKEN_KEY)
  if (legacy) {
    sessionStorage.setItem(API_TOKEN_KEY, legacy)
    localStorage.removeItem(API_TOKEN_KEY)
  }
  return legacy ?? ''
}
export function setApiToken(token: string | null) {
  localStorage.removeItem(API_TOKEN_KEY)
  if (token) sessionStorage.setItem(API_TOKEN_KEY, token)
  else sessionStorage.removeItem(API_TOKEN_KEY)
}

export async function authenticateWithSmartId(userId: string): Promise<{ accessToken: string; displayName: string }> {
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
  const [, payload] = token.accessToken.split('.')
  if (!payload) throw new ApiError(500, 'AUTH_TOKEN_INVALID', 'Authentication returned an invalid token.')
  try {
    const claims = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/'))) as { name?: string }
    if (!claims.name) throw new ApiError(500, 'AUTH_NAME_MISSING', 'Authentication returned no user name.')
    return { accessToken: token.accessToken, displayName: claims.name }
  } catch (error) {
    if (error instanceof ApiError) throw error
    throw new ApiError(500, 'AUTH_TOKEN_INVALID', 'Authentication returned an invalid token.')
  }
}

export interface MortgageApi {
  kind: 'http' | 'mock'
  create(): Promise<ApplicationResponse>
  get(id: string): Promise<ApplicationResponse>
  update(id: string, section: SectionPath, body: object): Promise<ApplicationResponse>
  missingFields(id: string): Promise<string[]>
  validation(id: string): Promise<Issue[]>
  generateOffers(id: string): Promise<ApiOffer[]>
  previewOffers(application: Application): Promise<ApiOffer[]>
  recommendation(id: string): Promise<Recommendation>
  simulate(id: string, body: { propertyPrice?: number; downPayment?: number; loanTermYears?: number }): Promise<Simulation>
  selectOffer(id: string, offerId: string): Promise<ApplicationResponse>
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
    const headers: Record<string, string> = { 'Accept-Language': document.documentElement.lang === 'en' ? 'en' : 'et' }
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
    previewOffers: async (application) => {
      const request = {
        propertyPrice: application.kinnisvara_ostu_muugi_hind,
        downPayment: application.omafinantseering,
        loanPeriodYears: application.laenu_tahtaeg_aastates,
        monthlyNetIncome: application.igakuine_netosissetulek,
        existingLoanPayments: application.praegused_laenumaksed,
        otherMonthlyIncome: application.muu_sissetulek,
      }
      const endpoint = baseUrl + '/api/scenarios'
      const create = await fetch(endpoint, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(request) })
      if (!create.ok) {
        const error = await create.json().catch(() => ({}))
        throw new ApiError(create.status, error.code ?? 'SCENARIO_FAILED', error.message ?? 'Unable to calculate offers.', error.issues ?? [])
      }
      const scenario = await create.json() as { id: string; conversionToken?: string }
      if (scenario.conversionToken) {
        localStorage.setItem('kl.scenarioId', scenario.id)
        localStorage.setItem('kl.conversionToken', scenario.conversionToken)
      }
      const response = await fetch(`${endpoint}/${scenario.id}/offers`, { method: 'POST' })
      if (!response.ok) {
        const error = await response.json().catch(() => ({}))
        throw new ApiError(response.status, error.code ?? 'OFFER_FAILED', error.message ?? 'Unable to load offers.', error.issues ?? [])
      }
      const offers = await response.json() as { offers: ScenarioOfferRaw[] }
      return offers.offers.map(mapScenarioOffer)
    },
    recommendation: (id) => call('GET', `/${id}/recommendation`),
    simulate: (id, body) => call('POST', `/${id}/simulate`, body),
    selectOffer: (id, offerId) => call('PUT', `/${id}/selected-offer`, { offerId }),
    submit: (id) => call('POST', `/${id}/submit`, { confirmed: true, acknowledgeDocumentWarnings: true }),
  }
}

const BASE = (import.meta.env.VITE_API_URL as string | undefined)?.replace(/\/$/, '')
export const api: MortgageApi = httpApi(BASE || 'http://localhost:5044')

export async function createAuthenticatedApplication(application: Application): Promise<string> {
  const scenarioId = localStorage.getItem('kl.scenarioId')
  const conversionToken = localStorage.getItem('kl.conversionToken')
  // Editing a scenario must keep the existing owned application and its
  // uploaded documents. A new guest calculation is NOT a new application.
  const existingId = localStorage.getItem('kl.apiId')
  if (existingId && getApiToken()) {
    try {
      const existing = await api.get(existingId)
      if (existing.status !== 'Submitted') {
        localStorage.removeItem('kl.conversionToken')
        return existingId
      }
      throw new ApiError(409, 'INVALID_SUBMISSION_STATE',
        'Submitted applications cannot be edited; start a new demo application.')
    } catch (error) {
      if (error instanceof ApiError && error.status === 404)
        localStorage.removeItem('kl.apiId')
      else throw error
    }
  }
  if (!scenarioId || !conversionToken) {
    throw new ApiError(409, 'SCENARIO_MISSING',
      'The preliminary scenario is no longer available. Recalculate your bank offers to continue.')
  }
  const response = await fetch(`${BASE || 'http://localhost:5044'}/api/applications/from-scenario`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${getApiToken()}` },
    body: JSON.stringify({ scenarioId, conversionToken }),
  })
  if (!response.ok) {
    const failure = await response.json().catch(() => ({}))
    throw new ApiError(response.status, failure.code ?? 'CONVERSION_FAILED',
      failure.message ?? 'The preliminary scenario cannot be continued. Start a new journey.', failure.issues ?? [])
  }
  const created = await response.json() as ApplicationResponse
  localStorage.removeItem('kl.conversionToken')
  localStorage.setItem('kl.apiId', created.id)
  const sections = toApiSections(application)
  // A guest only provides scenario data. Required personal/employment fields are
  // completed after authentication, not sent as invalid empty section updates.
  if (sections.propertyInfo.propertyType && sections.propertyInfo.location) {
    await api.update(created.id, 'property', sections.propertyInfo)
  }
  if (sections.financialInfo.existingLoanPayments !== null) {
    await api.update(created.id, 'financial-info', sections.financialInfo)
  }
  if (sections.employmentInfo.employmentType && sections.employmentInfo.monthlyNetIncome !== null) {
    await api.update(created.id, 'employment', sections.employmentInfo)
  }
  if (sections.personalInfo.firstName && sections.personalInfo.lastName && sections.personalInfo.birthDate &&
      sections.personalInfo.email && sections.personalInfo.phone && sections.personalInfo.maritalStatus) {
    await api.update(created.id, 'personal-info', sections.personalInfo)
  }
  return created.id
}


