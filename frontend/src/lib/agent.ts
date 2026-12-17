import type { Application } from '../data'
import type { Locale } from '../i18n'
import type { FieldKey, Extraction } from './extract'
import { scenarioFields } from './validate'
import { displayBankName, getApiToken, type GuestSimulation } from './api'

export type IntakeIntent = 'provide_data' | 'question' | 'what_if' | 'clarify'
export type IntakeInterpretation = {
  intent: IntakeIntent
  reply: string
  /** A focused optional next step selected by the conversation planner. */
  followUp?: string | null
  /** Named field only when the follow-up is requesting a financial input. */
  followUpField?: FieldKey | null
  suggestedReplies?: string[]
  targetMonthlyPayment?: number | null
  nextAction?: 'none' | 'compare_terms'
  requiresConfirmation: boolean
  simulation?: GuestSimulation
  updates: { field: FieldKey; value: string }[]
}
const API = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
const permissible = new Set<string>([...scenarioFields, 'muu_sissetulek', 'kaastaotleja'])

export function toStructuredContext(app: Application): Record<string, string> {
  return Object.fromEntries(
    app.teada.filter((field) => permissible.has(field))
      .map((field) => [field, String(app[field as keyof Application] ?? '')]),
  )
}

export async function interpretIntakeMessage(
  message: string, language: Locale, expecting: FieldKey | null, app: Application,
  decisionPriority?: 'monthly' | 'interest', preferredMonthlyPayment?: number,
): Promise<IntakeInterpretation> {
  const storageKey = 'kl.copilotSession'
  let sessionId = sessionStorage.getItem(storageKey)
  if (!sessionId) {
    sessionId = crypto.randomUUID()
    sessionStorage.setItem(storageKey, sessionId)
  }
  const response = await fetch(API + '/api/copilot/conversation', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      message, language, sessionId, decisionPriority, preferredMonthlyPayment,
      scenarioId: localStorage.getItem('kl.scenarioId') || null,
      expectedField: expecting && permissible.has(expecting) ? expecting : null,
      currentFields: toStructuredContext(app),
    }),
  })
  if (!response.ok) {
    const body = await response.json().catch(() => ({}))
    throw new Error(body.code ?? ('INTAKE_HTTP_' + response.status))
  }
  const result = await response.json() as IntakeInterpretation
  if (!['provide_data', 'question', 'what_if', 'clarify'].includes(result.intent) ||
      !Array.isArray(result.updates)) throw new Error('INTAKE_INVALID_RESPONSE')
  return {
    ...result,
    simulation: result.simulation ? {
      ...result.simulation,
      baseline: result.simulation.baseline.map(mapConversationOffer),
      simulated: result.simulation.simulated.map(mapConversationOffer),
      alternatives: result.simulation.alternatives?.map((option) => ({
        ...option, offers: option.offers.map(mapConversationOffer),
      })) ?? [],
    } : undefined,
    updates: result.updates.filter((update) =>
      permissible.has(update.field) && typeof update.value === 'string' && update.value.length <= 120),
  }
}

export async function askMortgageGuidance(message: string, language: Locale, preferScenario = false): Promise<string> {
  if (message.length > 1000) throw new Error('GUIDANCE_MESSAGE_TOO_LONG')
  const scenarioId = localStorage.getItem('kl.scenarioId')
  const applicationId = localStorage.getItem('kl.apiId')
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  if (!preferScenario && applicationId && getApiToken()) headers.Authorization = 'Bearer ' + getApiToken()
  const response = await fetch(API + '/api/copilot/interactions', {
    method: 'POST', headers,
    body: JSON.stringify({
      capability: 'mortgage.guidance', message, language,
      ...(!preferScenario && applicationId && getApiToken() ? { applicationId } : scenarioId ? { scenarioId } : {}),
    }),
  })
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { code?: unknown } | null
    throw new Error(typeof body?.code === 'string' ? body.code : 'GUIDANCE_HTTP_' + response.status)
  }
  return ((await response.json()) as { message: string }).message
}

// Conversation responses can contain the raw backend scenario-offer schema
// (totalInterestRate/loanPeriodYears), unlike /scenarios API calls which
// are normalized by api.ts. Normalize both formats before rendering what-if.
function mapConversationOffer(offer: import('./api').ApiOffer & {
  totalInterestRate?: number; loanPeriodYears?: number;
  interestMargin?: number; referenceRate?: number; totalInterestCost?: number
}): import('./api').ApiOffer {
  const interestRate = offer.interestRate ?? offer.totalInterestRate
  const loanTermYears = offer.loanTermYears ?? offer.loanPeriodYears
  if (interestRate == null || loanTermYears == null) throw new Error('INVALID_SIMULATION_OFFER')
  return {
    ...offer,
    bankName: displayBankName(offer.bankName),
    interestRate,
    loanTermYears,
  }
}

/** Model proposes values; deterministic client and server validation decide whether they can be used. */
export function structuredUpdatesToPatch(
  updates: IntakeInterpretation['updates'], app: Application,
): Extraction | null {
  const patch: Partial<Application> = {}
  const found: FieldKey[] = []
  const priceValue = updates.find((update) => update.field === 'kinnisvara_ostu_muugi_hind')
  const effectivePrice = priceValue ? Number(priceValue.value) : app.kinnisvara_ostu_muugi_hind
  for (const { field, value } of updates) {
    if (!permissible.has(field) || found.includes(field)) continue
    if (field === 'kaastaotleja') {
      if (value !== 'true' && value !== 'false') return null
      patch.kaastaotleja = value === 'true'
    } else if (field === 'kinnisvara_tyyp') {
      if (!['Korter', 'Maja', 'Ridaelamu', 'Krunt'].includes(value)) return null
      patch.kinnisvara_tyyp = value
    } else if (field === 'asukoht') {
      if (!/^[\p{L}\p{M} .'-]{2,80}$/u.test(value)) return null
      patch.asukoht = value
    } else {
      const percent = field === 'omafinantseering' && value.endsWith('%')
      const number = Number(percent ? value.slice(0, -1) : value)
      if (!Number.isFinite(number)) return null
      if (field === 'omafinantseering' && percent) {
        if (effectivePrice <= 0 || number <= 0 || number >= 100) return null
        patch.omafinantseering = Math.round(effectivePrice * number / 100)
      } else {
        if (field === 'kinnisvara_ostu_muugi_hind') patch.kinnisvara_ostu_muugi_hind = number
        else if (field === 'omafinantseering') patch.omafinantseering = number
        else if (field === 'laenu_tahtaeg_aastates') patch.laenu_tahtaeg_aastates = number
        else if (field === 'igakuine_netosissetulek') patch.igakuine_netosissetulek = number
        else if (field === 'praegused_laenumaksed') patch.praegused_laenumaksed = number
        else if (field === 'muu_sissetulek') patch.muu_sissetulek = number
        else return null
      }
    }
    found.push(field)
  }
  if (patch.kinnisvara_ostu_muugi_hind !== undefined || patch.omafinantseering !== undefined) {
    patch.laenusumma = Math.max(0,
      (patch.kinnisvara_ostu_muugi_hind ?? app.kinnisvara_ostu_muugi_hind) -
      (patch.omafinantseering ?? app.omafinantseering))
  }
  return { patch, found }
}
