import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowRight, Award, Check, FileText, Loader2, Paperclip, Pencil, Send, Sparkles, Trash2, UploadCloud } from 'lucide-react'
import { BANKS, DOC_FEEDBACK, answer, type Application, type Bank, type Doc } from '../data'
import { AgentAvatar, Button, Typing, cx } from '../components/ui'
import { validateScenario, scenarioFields } from '../lib/validate'
import { interpretIntakeMessage, structuredUpdatesToPatch } from '../lib/agent'
import type { Extraction } from '../lib/extract'
import { calculate, eur, pct, type EuriborState } from '../lib/loan'
import { FIELDS, GROUPS, REQUIRED, extract, field, isKnown, nextQuestion, type FieldKey } from '../lib/extract'
import { ApiError, REASON_TEXT, SECTION_PATH, api as defaultApi, changedSections, getApiToken, toApiSections, offerPassesChecks, translateAffordabilityReasons, simulateGuestScenario, type GuestSimulation, type ApiOffer, type Issue, type MortgageApi, type Recommendation, type Sections, type Simulation, type Status } from '../lib/api'
import { appCopy, type Locale } from '../i18n'
import { localizePropertyType } from '../lib/propertyType'

type Props = {
  locale: Locale
  app: Application
  set: (patch: Partial<Application>) => void
  onDone: () => void
  euribor: EuriborState
  docs: Doc[]
  setDocs: (fn: (d: Doc[]) => Doc[]) => void
  onDocsStage: () => void
  onChoose: (bank: Bank) => void
}

const GUEST_REQUIRED: FieldKey[] = scenarioFields

const nextOfferEstimateNeeded = (a: Application) =>
  GUEST_REQUIRED.some((key) => !isKnown(a,key))


function validateIncomeInput(text: string, locale: Locale): string | null {
  const t = text.toLowerCase().trim()
  if (/\$|\busd\b|\bdollar/.test(t))
    return locale === 'et'
      ? 'Kas see summa on dollarites? Palun sisesta kuine netosissetulek eurodes.'
      : 'Is this in dollars? Please enter monthly net income in euros.'
  const matches = [...t.matchAll(/(\d+(?:[.,]\d{1,2})?)\s*(k\b|tuhat\b)?/g)]
  if (matches.length !== 1) return null
  const n = Number(matches[0][1].replace(',', '.')) * (matches[0][2] ? 1000 : 1)
  if (n > 100000 || n <= 0)
    return locale === 'et'
      ? 'Kuine netosissetulek peab olema suurem kui 0 € ja kuni 100 000 €. Palun kontrolli summat ja sisesta see eurodes.'
      : 'Monthly net income must be above €0 and at most €100,000. Please check the figure and enter it in euros.'
  return null
}


const asksLoanTermAdvice = (text: string) => {
  const twentyFive = /(?:^|\D)25(?=\D|$)/.test(text)
  const thirty = /(?:^|\D)30(?=\D|$)/.test(text)
  const asking = /(?:^|[\s,.?])(parem|better|mis|which|või|voi|or|ei tea|not sure|voib olla)(?:[\s,.?]|$)/i.test(text)
  const loanTerm = /aast|years?|laenuperiood|loan term/i.test(text)
  return (twentyFive || thirty) && asking && (loanTerm || (twentyFive && thirty))
}
const termAdvice = (locale: Locale) => locale === 'et'
  ? '25 aasta puhul on tavaliselt kuumakse suurem, aga kogu intressikulu väiksem. 30 aasta puhul on kuumakse väiksem, kuid maksad intressi kauem. Saan mõlemad variandid sinu andmetega võrrelda, kui kõik finantsandmed on olemas. Kumba perioodi soovid esialgu kasutada?'
  : 'A 25-year term usually means a higher monthly payment but less total interest. A 30-year term usually lowers the monthly payment but increases total interest. We can compare both using your details. Which term should we start with?'
const needsNetClarification = (text: string) =>
  /\b(brutto|gross)\b/i.test(text) && /(palk|income|salary|sissetulek|teenin|earn|\d)/i.test(text)
const netClarification = (locale: Locale) => locale === 'et'
  ? 'Brutopalk ja netopalk ei ole sama. Kodulaenu arvutuseks vajan sinu praegust netosissetulekut ehk summat, mis pärast makse kontole laekub. Kui suur see on?'
  : 'Gross and net salary are different. I need your current monthly take-home pay after taxes. How much is it?'


export function useLoanFigures(app: Application, euribor: number) {
  const tulud_kokku = app.igakuine_netosissetulek + (app.muud_sissetulekud_olemas ? app.renditulu + app.sotsiaaltoetused + app.muu_sissetulek : app.muu_sissetulek)
  // Detailed obligations list wins over the quick estimate
  const kohustused_kokku = app.kohustusi_valjaspool_panka && app.kohustused.length ? app.kohustused.reduce((s, k) => s + (k.kuumakse || 0), 0) : app.praegused_laenumaksed
  const c = calculate(
    {
      kinnisvara_maksumus: app.kinnisvara_ostu_muugi_hind,
      sissemakse_summa: app.omafinantseering,
      laenu_tahtaeg_aastates: app.laenu_tahtaeg_aastates,
      laenusaajate_arv: app.kaastaotleja ? 2 : 1,
      netosissetulek_kuus: tulud_kokku,
      praegused_laenukohustused_kuus: kohustused_kokku,
      ulalpeetavate_arv: app.ulalpeetavate_arv,
      kasutaja_intress: app.kasutaja_intress,
    },
    euribor,
  )
  const kuumakse = calculate({ kinnisvara_maksumus: app.laenusumma, sissemakse_summa: 0, laenu_tahtaeg_aastates: app.laenu_tahtaeg_aastates, laenusaajate_arv: 1, netosissetulek_kuus: 1, praegused_laenukohustused_kuus: 0, ulalpeetavate_arv: 0, kasutaja_intress: app.kasutaja_intress }, euribor).kuumakse
  const maksevoime = tulud_kokku - app.leibkonna_kommunaalkulud_yyr - kohustused_kokku
  const ltv = app.kinnisvara_ostu_muugi_hind ? (app.laenusumma / app.kinnisvara_ostu_muugi_hind) * 100 : 0
  return { ...c, tulud_kokku, kohustused_kokku, kuumakse, maksevoime, ltv }
}

type BotMsg = { id: number; from: 'bot'; text: string; typing?: boolean; found?: FieldKey[]; offers?: { list: ApiOffer[]; rec: Recommendation; final?: boolean }; sim?: { result: Simulation; base: number }; guestSim?: GuestSimulation; action?: 'offers' | 'review' | 'send'; ask?: string }
type Msg = { id: number; from: 'user'; text: string; file?: string } | BotMsg
type ChatState = { msgs: Msg[]; expecting: FieldKey | null }

const API_KEY = 'kl.apiId'

// Match the backend's weighted recommendation, rather than independently
// declaring the cheapest full-term repayment to be the universal winner.
function recommendIndicativeOffers(offers: ApiOffer[]): Recommendation | null {
  const eligible = offers.filter(offerPassesChecks)
  if (!eligible.length) return null
  const minRate = Math.min(...eligible.map((offer) => offer.interestRate))
  const minMonthly = Math.min(...eligible.map((offer) => offer.monthlyPayment))
  const minTotal = Math.min(...eligible.map((offer) => offer.totalRepayment))
  const relative = (best: number, value: number) => value === 0 ? (best === 0 ? 1 : 0) : best / value
  const rank = eligible.map((offer) => ({
    offer,
    score: Math.round((relative(minRate, offer.interestRate) * 0.4 +
      relative(minMonthly, offer.monthlyPayment) * 0.3 +
      relative(minTotal, offer.totalRepayment) * 0.3) * 10000) / 100,
  })).sort((a, b) => b.score - a.score || a.offer.bankName.localeCompare(b.offer.bankName))
  const winner = rank[0]
  return {
    bankName: winner.offer.bankName,
    score: winner.score,
    reasonCodes: [
      ...(winner.offer.interestRate === minRate ? ['LOWEST_INTEREST_RATE'] : []),
      ...(winner.offer.monthlyPayment === minMonthly ? ['LOWEST_MONTHLY_PAYMENT'] : []),
      ...(winner.offer.totalRepayment === minTotal ? ['LOWEST_TOTAL_REPAYMENT'] : []),
    ],
  }
}

const EN_FIELD_LABELS: Partial<Record<FieldKey, string>> = {
  kinnisvara_ostu_muugi_hind: 'Home price',
  omafinantseering: 'Down payment',
  kinnisvara_tyyp: 'Property type',
  asukoht: 'Location',
  laenu_tahtaeg_aastates: 'Term',
  igakuine_netosissetulek: 'Net income',
  toosuhe: 'Employment',
  muu_sissetulek: 'Other income',
  praegused_laenumaksed: 'Loan payments',
  krediitkaardi_limiidid: 'Credit card limit',
  eesnimi: 'First name',
  perenimi: 'Last name',
  synniaeg: 'Date of birth',
  perekonnaseis: 'Marital status',
  ulalpeetavate_arv: 'Dependants',
  telefon: 'Phone',
  email: 'Email',
}
const EN_GROUPS: Record<string, string> = { 'Vara ja laen': 'Property and loan', 'Töö ja sissetulek': 'Work and income', Kohustused: 'Obligations', Isiklik: 'Personal' }
const EN_DOCS: Record<string, string> = {
  statement: 'Bank statement (6 months)',
  employment: 'Employment contract',
  contract: 'Sale or reservation contract',
  valuation: 'Property valuation report',
}
const EN_QUESTIONS: Partial<Record<FieldKey, string>> = {
  kinnisvara_ostu_muugi_hind: 'What home are you buying and what is its price?',
  omafinantseering: 'How much is your down payment? You can give it in euros or as a percentage, for example “15%”.',
  kinnisvara_tyyp: 'Is it an apartment, house, terraced house, or plot?',
  asukoht: 'Which city or municipality is the home in?',
  laenu_tahtaeg_aastates: 'For how many years would you like to take the loan? The most common term is 30 years.',
  igakuine_netosissetulek: 'How much do you take home each month after taxes?',
  toosuhe: 'What is your employment status?',
  muu_sissetulek: 'Do you have any other regular income, such as rental income?',
  praegused_laenumaksed: 'Do you currently have loans, leasing, or instalment payments? If so, what is the total monthly payment?',
  krediitkaardi_limiidid: 'Do you have a credit card? Banks also take the credit limit into account.',
  eesnimi: 'What is your first name?',
  perenimi: 'What is your last name?',
  synniaeg: 'What is your date of birth (DD.MM.YYYY)?',
  perekonnaseis: 'What is your marital status?',
  ulalpeetavate_arv: 'Do you have children or other dependants?',
  telefon: 'Lastly, your contact details: what is your phone number and email address?',
  email: 'What is your email address?',
}
const EN_CHIPS: Partial<Record<FieldKey, string[]>> = {
  omafinantseering: ['15%', '20%', '25%'],
  kinnisvara_tyyp: ['Apartment', 'House', 'Terraced house', 'Plot'],
  asukoht: ['Tallinn', 'Tartu', 'Pärnu'],
  laenu_tahtaeg_aastates: ['20 years', '25 years', '30 years'],
  toosuhe: ['Permanent employment', 'Fixed-term employment', 'Self-employed', 'Entrepreneur', 'Other'],
  muu_sissetulek: ['No other income'],
  praegused_laenumaksed: ['No loans'],
  krediitkaardi_limiidid: ['No credit card'],
  perekonnaseis: ['Single', 'Married', 'Cohabiting', 'Divorced', 'Widowed'],
  ulalpeetavate_arv: ['None', '1', '2', '3'],
}

const ISSUE_TEXT: Record<string, string> = {
  DOWN_PAYMENT_TOO_LOW: 'Sissemakse peab olema vähemalt 15% kodu hinnast.',
  DOWN_PAYMENT_EXCEEDS_PRICE: 'Sissemakse ei saa olla suurem kui kodu hind.',
}
const EN_ISSUE_TEXT: Record<string, string> = {
  DOWN_PAYMENT_TOO_LOW: 'The down payment must be at least 15% of the home price.',
  DOWN_PAYMENT_EXCEEDS_PRICE: 'The down payment cannot be higher than the home price.',
}

export function Intake({ locale, app, set, onDone, docs, setDocs, onDocsStage, onChoose }: Props) {
  const copy = appCopy[locale]
  const fieldLabel = (key: FieldKey) => locale === 'en' ? (EN_FIELD_LABELS[key] ?? field(key).label) : field(key).label
  const questionText = (key: FieldKey) => locale === 'en' ? (EN_QUESTIONS[key] ?? field(key).question) : field(key).question
  const fieldChips = (key: FieldKey) => locale === 'en' ? (EN_CHIPS[key] ?? field(key).chips) : field(key).chips
  const groupLabel = (group: string) => locale === 'en' ? (EN_GROUPS[group] ?? group) : group
  const documentTitle = (id: string, title: string) => locale === 'en' ? (EN_DOCS[id] ?? title) : title
  const issueText = (i: Issue) => locale === 'en' ? (EN_ISSUE_TEXT[i.code] ?? i.message) : (ISSUE_TEXT[i.code] ?? i.message)
  const faqAnswer = (question: string) => {
    if (locale === 'et') return answer(question)
    const text = question.toLowerCase()
    if (text.includes('margin')) return 'The margin is the bank’s addition to the interest rate. It remains the same for the duration of the loan. Your interest rate equals Euribor plus the margin.'
    if (text.includes('euribor')) return 'Euribor is the interest rate at which European banks lend to one another. It changes over time, and your monthly payment changes with it.'
    if (text.includes('apr') || text.includes('cost')) return 'APR shows the total annual cost of the loan, including fees. It helps you compare offers fairly.'
    if (text.includes('ltv')) return 'LTV shows how much of the property price is covered by the loan. For example, 85% LTV means you pay 15% yourself.'
    if (text.includes('down payment')) return 'The down payment is the part of the property price you pay from your own funds. It is usually at least 15%.'
    if (text.includes('fixed') || text.includes('variable')) return 'A fixed interest rate stays the same for the agreed period. A variable rate changes with Euribor.'
    if (text.includes('monthly payment')) return 'The monthly payment is the amount you pay the bank each month, including both principal and interest.'
    return 'I can explain margin, Euribor, APR, LTV, down payments, and fixed or variable interest rates.'
  }
  const localizedValue = (key: FieldKey, value: string) => {
    if (key === 'kinnisvara_tyyp') return localizePropertyType(value, locale)
    if (locale === 'en') {
      return value.replace('Puudub', 'None').replace('Puuduvad', 'None').replace('aastat', 'years').replace('/ kuu', '/ month')
    }
    return value
  }
  const [chat, setChat] = useState<ChatState>(() => {
    try {
      const stored = localStorage.getItem('kl.intakeChat')
      if (!stored) return { msgs: [], expecting: null }
      const parsed = JSON.parse(stored) as ChatState
      const msgs = Array.isArray(parsed.msgs) ? parsed.msgs.filter((message) => !('typing' in message && message.typing) && message.text) : []
      return typeof parsed.expecting !== 'undefined' ? { msgs, expecting: parsed.expecting } : { msgs: [], expecting: null }
    } catch {
      return { msgs: [], expecting: null }
    }
  })
  const [draft, setDraft] = useState('')
  const [status, setStatus] = useState<Status>('Draft')
  const [issues, setIssues] = useState<Issue[]>([])
  const [flash, setFlash] = useState<FieldKey[]>([])
  const [busy, setBusy] = useState(false)
  const [agentAvailable, setAgentAvailable] = useState(true)
  const nextAgentRetryAt = useRef(0)
  const [pending, setPending] = useState<{ text: string; expected: FieldKey | null; parsed: Extraction } | null>(null)
  const [uploadTarget, setUploadTarget] = useState<string | undefined>()
  const id = useRef(Math.max(0, ...chat.msgs.map((m) => m.id)))
  const apiRef = useRef<MortgageApi>(defaultApi)
  const appRef = useRef(app)
  const initialized = useRef(false)
  appRef.current = app
  const end = useRef<HTMLDivElement>(null)
  const fileInput = useRef<HTMLInputElement>(null)

  useEffect(() => {
    const persisted: ChatState = {
      ...chat,
      msgs: chat.msgs.filter((message) => !('typing' in message && message.typing) && message.text),
    }
    localStorage.setItem('kl.intakeChat', JSON.stringify(persisted))
  }, [chat])
  useEffect(() => {
    end.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
  }, [chat.msgs.length, busy])

  const known = GUEST_REQUIRED.filter((key) => isKnown(app, key)).length
  const progressGroups = [
    { label: locale === 'et' ? 'Kodu ja laen' : 'Home & loan',
      fields: GUEST_REQUIRED.filter(key => ['kinnisvara_ostu_muugi_hind','omafinantseering','kinnisvara_tyyp','asukoht','laenu_tahtaeg_aastates'].includes(key)) },
    { label: locale === 'et' ? 'Sissetulek ja kohustused' : 'Income & obligations',
      fields: GUEST_REQUIRED.filter(key => ['igakuine_netosissetulek','praegused_laenumaksed'].includes(key)) },
  ]
  const missingInputs = GUEST_REQUIRED.filter(key => !isKnown(app,key))
  const progressPercent = Math.round((known / GUEST_REQUIRED.length) * 100)
  const offersReady = Boolean(localStorage.getItem('kl.scenarioId')) &&
    chat.msgs.some(msg => msg.from === 'bot' && Boolean(msg.offers))
  const fieldsDone = known === GUEST_REQUIRED.length && !validateScenario(app, app.teada, locale) && issues.length === 0
  const reqDocs: Doc[] = []
  const docsDone = reqDocs.every((d) => d.status === 'verified')
  const nextDoc = undefined as Doc | undefined
  const complete = fieldsDone && docsDone

  const say = (m: Omit<BotMsg, 'id' | 'from'>, delay = 650) =>
    new Promise<void>((done) => {
      const mid = ++id.current
      setChat((c) => ({ ...c, msgs: [...c.msgs, { id: mid, from: 'bot', text: '', typing: true }] }))
      setTimeout(() => {
        setChat((c) => ({ ...c, msgs: c.msgs.map((x) => (x.id === mid ? { id: mid, from: 'bot', ...m } : x)) }))
        done()
      }, delay)
    })

  // ---- Backend sync: the Copilot only calls deterministic endpoints ----

  const ensureId = async (a: Application): Promise<string> => {
    const stored = localStorage.getItem(API_KEY)
    if (stored) {
      try {
        await apiRef.current.get(stored)
        return stored
      } catch (e) {
        throw e
      }
    }
    let created
    created = await apiRef.current.create()
    localStorage.setItem(API_KEY, created.id)
    const sections = toApiSections(a)
    for (const k of Object.keys(sections) as (keyof Sections)[]) await apiRef.current.update(created.id, SECTION_PATH[k], sections[k])
    return created.id
  }

  const sync = async (before: Application, after: Application) => {
    if (!getApiToken()) return { aid: '', missing: [], issues: [], status: 'Draft' as Status }
    const aid = await ensureId(before)
    const sections = toApiSections(after)
    let st: Status | null = null
    for (const k of changedSections(before, after)) st = (await apiRef.current.update(aid, SECTION_PATH[k], sections[k])).status
    if (!st) st = (await apiRef.current.get(aid)).status
    const [missing, iss] = await Promise.all([apiRef.current.missingFields(aid), apiRef.current.validation(aid)])
    setStatus(st)
    // In intake we display only scenario issues. Personal identity / contact details
    // belong to the authenticated application wizard, never the guest chat.
    const guestIssues = iss.filter(issue => scenarioFields.some((key) =>
      issue.field.toLowerCase().endsWith(field(key).api.toLowerCase())))
    setIssues(guestIssues)
    return { aid, missing, issues: guestIssues, status: st }
  }

  // ---- First visit greeting ----

  useEffect(() => {
    if (initialized.current) return
    initialized.current = true
    if (chat.msgs.length > 0) return
    setChat({ msgs: [], expecting: 'kinnisvara_ostu_muugi_hind' })
    const patch: Partial<Application> = {}
    const teada = new Set(app.teada ?? [])
    const next = { ...app, ...patch, teada: [...teada] }
    set({ ...patch, teada: next.teada })
    sync(app, next).catch(() => {})
    say({ text: copy.intake.greeting }, 500)
    const firstMessage = sessionStorage.getItem('kl.startMessage')
    if (firstMessage) {
      sessionStorage.removeItem('kl.startMessage')
      window.setTimeout(() => { void send(firstMessage, 'kinnisvara_ostu_muugi_hind') }, 700)
    }
    // The intake chat is initialized once; changing language must not erase its history.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])


  const applyAnswer = async (text: string, expecting: FieldKey | null, proposal?: Extraction, conversationalReply?: string): Promise<boolean> => {
    const before = appRef.current
    const { patch, found } = proposal ?? extract(text, before, expecting ?? undefined)

    // Same read-only guest simulation for the deterministic fallback.
    if (/mis siis kui|kui .{0,30}oleks|what if/i.test(text) && found.length) {
      if (localStorage.getItem('kl.scenarioId')) {
        try {
          const result = await simulateGuestScenario({
            propertyPrice: patch.kinnisvara_ostu_muugi_hind,
            downPayment: patch.omafinantseering,
            loanPeriodYears: patch.laenu_tahtaeg_aastates,
          })
          await say({ text: locale === 'et'
            ? 'Võrdlesin variante; sinu andmed jäid samaks.'
            : 'I compared the alternatives without changing your details.', guestSim: result })
        } catch {
          await say({ text: locale === 'et'
            ? 'Võrdlemine ebaõnnestus. Kontrolli summasid ja proovi uuesti.'
            : 'Could not compare the scenarios. Check the figures and try again.' })
        }
      } else {
        await say({ text: locale === 'et'
          ? 'What-if arvutuse jaoks arvuta esmalt eelpakkumised.'
          : 'Please calculate your first offers before trying a what-if scenario.' })
      }
      return false
    }

    if (!found.length) {
      if (/\?|^(mis|mida|kuidas|miks|what|how|why)\b/i.test(text.trim())) {
        await say({ text: faqAnswer(text) })
        return false
      }
      const q = expecting ? field(expecting) : null
      await say({ text: q ? (locale === 'en' ? `I did not quite understand that. ${questionText(expecting!)}` : `Ma ei saanud sellest päris aru. ${questionText(expecting!)}`) : (locale === 'en' ? 'I did not quite understand that. Please clarify your answer.' : 'Ma ei saanud sellest päris aru. Palun täpsusta oma vastust.') })
      return false
    }

    const after: Application = { ...before, ...patch, teada: [...new Set([...(before.teada ?? []), ...found])] }
    const invalid = validateScenario(after, after.teada, locale)
    if (invalid) {
      await say({ text: invalid + (expecting ? '\n\n' + questionText(expecting) : '') })
      return false
    }
    // Any changed scenario input invalidates the old bank calculations, including
    // when the user returned from the authenticated application screen.
    const scenarioChanged = found.some((key) => scenarioFields.includes(key) &&
      String(before[key as keyof Application]) !== String(after[key as keyof Application]))
    // Persist authenticated changes before claiming they were saved.
    // Returning from Application must never leave a local-only mortgage price.
    let res: Awaited<ReturnType<typeof sync>>
    try {
      res = await sync(before, after)
    } catch {
      await say({ text: locale === 'et'
        ? 'Muudatust ei õnnestunud serverisse salvestada. Sinu varasemad andmed jäid alles. Proovi uuesti.'
        : 'Unable to save the change to the server. Your previous values remain unchanged. Please retry.' }, 150)
      return false
    }
    if (scenarioChanged) {
      localStorage.removeItem('kl.scenarioId')
      localStorage.removeItem('kl.conversionToken')
      setStatus('Draft') // Old offers are invalid after a price/term/income change.
      setIssues([])
      setChat((current) => ({ ...current,
        msgs: current.msgs.filter((m) => !('offers' in m && m.offers)) }))
    }
    set({ ...patch, teada: after.teada })
    setFlash(found)
    setTimeout(() => setFlash([]), 1800)
    const description = found.map((key) => {
      if (key === 'praegused_laenumaksed' && after.praegused_laenumaksed === 0)
        return locale === 'et' ? 'sul ei ole praegu laenumakseid' : 'you have no existing loan payments'
      if (key === 'muu_sissetulek' && after.muu_sissetulek === 0)
        return locale === 'et' ? 'muu sissetulek puudub' : 'you have no other income'
      return `${fieldLabel(key).toLowerCase()} ${localizedValue(key, field(key).show(after))}`
    }).join(', ')
    const parts = [conversationalReply?.trim() ||
      `${locale === 'et' ? 'Panin kirja' : 'Recorded'}: ${description}.`]
    // Bank-specific monthly payments, affordability and DSTI come from the backend.
    if (isKnown(after, 'kinnisvara_ostu_muugi_hind') &&
        isKnown(after, 'omafinantseering') &&
        (found.includes('kinnisvara_ostu_muugi_hind') || found.includes('omafinantseering'))) {
      parts.push(`${copy.intake.loanEstimate} ${eur(after.laenusumma)}.`)
      if (nextOfferEstimateNeeded(after))
        parts.push(locale === 'et'
          ? 'Kuumakse ja maksevõime kontrollin pärast kõigi finantsandmete sisestamist.'
          : 'I will check monthly payments and affordability after all financial details are entered.')
    }
    res?.issues.forEach((i) => parts.push(issueText(i)))

    const nextKey = GUEST_REQUIRED.find((key) => !isKnown(after, key))
    const q = nextKey ? { field: nextKey } : null
    setChat((c2) => ({ ...c2, expecting: q?.field ?? null }))
    if (GUEST_REQUIRED.every((key) => isKnown(after, key)) && (!res || !res.issues.length)) {
      parts.push(copy.intake.allRequired)
      const extra = q ? `\n\n${locale === 'en' ? 'If you wish, you can also clarify: ' : 'Kui soovid, täpsusta veel: '}${questionText(q.field).charAt(0).toLowerCase()}${questionText(q.field).slice(1)}` : ''
      await say({ text: `${parts.join(' ')}${extra}\n\n${copy.intake.calculateOffers}`, found, action: 'offers' })
      await askDocs()
      return true
    }
    await say({ text: parts.join(' ') + (q ? `\n\n${questionText(q.field)}` : ''), found })
    return true
  }

  // ---- Documents are asked for in the chat, one at a time ----

  const askDocs = async () => {
    const missing = reqDocs.filter((d) => d.status !== 'verified')
    if (!missing.length) return
    onDocsStage()
    const list = missing.map((d) => documentTitle(d.id, d.title).toLowerCase()).join(locale === 'et' ? ' ja ' : ' and ')
    await say({ text: locale === 'et'
      ? `Pankade jaoks on vaja veel ${missing.length === 1 ? 'üht dokumenti' : `${missing.length} dokumenti`}: ${list}. Lisa siia esmalt ${documentTitle(missing[0].id, missing[0].title).toLowerCase()} (PDF või pilt).`
      : `The banks still need ${missing.length === 1 ? 'one document' : `${missing.length} documents`}: ${list}. Please add the ${documentTitle(missing[0].id, missing[0].title).toLowerCase()} first (PDF or image).`, ask: missing[0].id }, 900)
  }

  const upload = async (file: File, docId = nextDoc?.id) => {
    if (!docId || !file) return
    await say({ text: locale === 'en'
      ? 'You can add documents after choosing a bank and signing in.'
      : 'Dokumente saad lisada pärast panga valimist ja sisselogimist.' }, 300)
  }

  const removeDocument = (docId: string) => {
    if (busy) return
    setDocs((current) => current.map((doc) => doc.id === docId
      ? { ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined }
      : doc))
  }

  // ---- Send to banks → real offers arrive in the chat, user decides here ----

  // Anonymous pre-qualification: indicative mock offers, no personal data sent to banks.
  const sendToBanks = async (banks: Bank[]) => {
    await genOffers(banks)
  }

  const send = async (text: string, expecting = chat.expecting) => {
    const t = text.trim()
    if (!t || busy) return
    if (pending) {
      const answer = t.toLowerCase().replace(/[.!?]/g, '').trim()
      if (/^(jah|jaa|ja|yes|y|ok|kinnitan|confirm)$/.test(answer)) {
        const accepted = pending
        setPending(null)
        setDraft('')
        setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: t }] }))
        await applyAnswer(accepted.text, accepted.expected, accepted.parsed)
        return
      }
      if (/^(ei|no|cancel|muuda|ei kinnita)$/.test(answer)) {
        setPending(null)
        setDraft('')
        await say({ text: locale === 'et' ? 'Selge, ma ei salvestanud seda summat. Kirjuta õige väärtus.' : 'Understood. That amount was not saved. Enter the correct value.' }, 140)
        return
      }
      // A new value replaces the pending suggestion, not the existing application.
      setPending(null)
    }
    setDraft('')
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: t }] }))
    setBusy(true)
    try {
      // The server-side conversational agent owns intent, memory and tool selection.
      // Deterministic parsing remains a fallback ONLY when the provider is unavailable.
      if (!agentAvailable && Date.now() < nextAgentRetryAt.current) {
        if (needsNetClarification(t)) {
          await say({ text: netClarification(locale) }, 160)
          return
        }
        if (asksLoanTermAdvice(t)) {
          await say({ text: termAdvice(locale) }, 160)
          return
        }
        if (expecting === 'igakuine_netosissetulek') {
          const clear = validateIncomeInput(t, locale)
          if (clear) { await say({ text: clear }, 160); return }
        }
        await applyAnswer(t, expecting)
        return
      }
      const bankQuestion = /\b(seb|luminor|swedbank)\b/i.exec(t)
      if (bankQuestion && /miks|why|sob|eligible|tingimus|qualify|soovit/i.test(t)) {
        const lastOffers = [...chat.msgs].reverse().find((m): m is BotMsg =>
          m.from === 'bot' && Boolean(m.offers))?.offers
        const offer = lastOffers?.list.find((x) =>
          x.bankName.toLowerCase() === bankQuestion[1].toLowerCase())
        if (offer) {
          const reasons = translateAffordabilityReasons(offer, locale)
          await say({ text: offerPassesChecks(offer)
            ? (locale === 'et' ? 'See pakkumine läbib praegu näitlikud tingimused.' : 'This offer passes the current modeled checks.')
            : (locale === 'et' ? `${offer.bankName} ei vasta eelhindamise tingimustele. ` : `${offer.bankName} does not meet the preliminary conditions. `) +
                reasons.join(' ') }, 160)
          return
        }
      }
      let interpretation
      try {
        interpretation = await interpretIntakeMessage(t, locale, expecting, appRef.current)
        if (!agentAvailable) setAgentAvailable(true)
      } catch (error) {
        // The mortgage journey remains usable without an API key. Never expose
        // provider or internal details in the customer-facing conversation.
        setAgentAvailable(false)
        // Retry the real conversational agent after a short cooldown, so a
        // transient provider timeout does not disable it for the whole journey.
        nextAgentRetryAt.current = Date.now() + 15_000
        await say({ text: locale === 'et'
          ? 'AI-assistent pole praegu saadaval. Jätkan põhiküsimustega; saad sisestada summad ja andmed tavapäraselt.'
          : 'The AI assistant is currently unavailable. You can still enter amounts and details using the guided questions.' }, 120)
        await applyAnswer(t, expecting)
        return
      }
      // If the model asks for confirmation but no structured change is pending,
      // respond with the precise missing question rather than another loop.
      if (/^(ja|jah|jaa|yes|y|kinnitan)$/i.test(t) &&
          interpretation.intent === 'clarify' && !pending) {
        const next = GUEST_REQUIRED.find((key) => !isKnown(appRef.current,key))
        await say({ text: locale === 'et'
          ? 'Selge. ' + (next ? questionText(next) : 'Kõik vajalikud laenuandmed on olemas.')
          : 'Understood. ' + (next ? questionText(next) : 'All required mortgage details are complete.') },150)
        return
      }
      if (interpretation.intent === 'question' || interpretation.intent === 'clarify') {
        await say({ text: interpretation.reply || (expecting
          ? questionText(expecting)
          : (locale === 'et' ? 'Mida soovid täpsustada?' : 'What would you like to clarify?')) }, 160)
        return
      }
      if (interpretation.intent === 'what_if') {
        await say({
          text: interpretation.reply || (locale === 'et'
            ? 'Sinu algseid andmeid ei muudetud.'
            : 'Your original inputs have not been changed.'),
          guestSim: interpretation.simulation,
        }, 160)
        return
      }
      const parsed = structuredUpdatesToPatch(interpretation.updates, appRef.current)
      if (!parsed?.found.length) {
        await say({ text: interpretation.reply || (locale === 'et'
          ? 'Palun täpsusta, millist summat või andmeid soovid lisada.'
          : 'Please clarify which amount or information you want to add.') }, 160)
        return
      }
      const hasActualChange = parsed.found.some((key) =>
        !isKnown(appRef.current, key) ||
        String(appRef.current[key as keyof Application]) !==
          String(parsed.patch[key as keyof Application]))
      if (!hasActualChange) {
        const remaining = GUEST_REQUIRED.find((key) => !isKnown(appRef.current, key))
        await say({ text: (locale === 'et'
          ? 'See teave on juba kirjas.'
          : 'I already have that information.') +
          (remaining ? '\n\n' + questionText(remaining) : '') }, 150)
        return
      }
      const changesExisting = parsed.found.some((key) =>
        isKnown(appRef.current, key) &&
        String(appRef.current[key as keyof Application]) !== String(parsed.patch[key as keyof Application]))
      const candidate = { ...appRef.current, ...parsed.patch, teada: [...new Set([...appRef.current.teada, ...parsed.found])] }
      const invalid = validateScenario(candidate, candidate.teada, locale)
      if (invalid) {
        await say({ text: invalid + (expecting ? '\n\n' + questionText(expecting) : '') }, 150)
        return
      }
      if (changesExisting) {
        setPending({ text: t, expected: expecting, parsed })
        await say({ text: (locale === 'et' ? 'Palun kinnita järgmised andmed:' : 'Please confirm these details:') +
          '\n\n' + parsed.found.map((key) =>
            fieldLabel(key) + ': ' + localizedValue(key, field(key).show(candidate))).join('\n') }, 160)
        return
      }
      await applyAnswer(t, expecting, parsed)
    } finally {
      setBusy(false)
    }
  }

  const applyWhatIf = async (inputs: import('../lib/api').GuestScenarioInputs) => {
    const before = appRef.current
    const patch: Partial<Application> = {}
    const found: FieldKey[] = []
    const fields = [
      ['propertyPrice', 'kinnisvara_ostu_muugi_hind'],
      ['downPayment', 'omafinantseering'],
      ['loanPeriodYears', 'laenu_tahtaeg_aastates'],
      ['monthlyNetIncome', 'igakuine_netosissetulek'],
      ['existingLoanPayments', 'praegused_laenumaksed'],
      ['otherMonthlyIncome', 'muu_sissetulek'],
    ] as const
    for (const [source, fieldKey] of fields) {
      const value = inputs[source]
      if (value !== undefined && value !== null &&
          value !== before[fieldKey as keyof Application]) {
        (patch as Record<string, unknown>)[fieldKey] = value
        found.push(fieldKey as FieldKey)
      }
    }
    if (!found.length) return
    if (found.includes('kinnisvara_ostu_muugi_hind') || found.includes('omafinantseering')) {
      patch.laenusumma = Math.max(0,
        (patch.kinnisvara_ostu_muugi_hind ?? before.kinnisvara_ostu_muugi_hind) -
        (patch.omafinantseering ?? before.omafinantseering))
    }
    const applied = await applyAnswer(locale === 'et' ? 'Kinnitan alternatiivse stsenaariumi.' : 'Apply alternative scenario.',
      null, { patch, found })
    if (applied) await say({ text: locale === 'et'
      ? 'Muudatus on salvestatud. Arvuta nüüd uued eelpakkumised.'
      : 'The change is saved. Calculate new indicative offers to proceed.' }, 150)
  }

  const genOffers = async (selectedBanks: Bank[] = [...BANKS]) => {
    if (busy) return
    const missing = GUEST_REQUIRED.filter((key) => !isKnown(appRef.current, key))
    const invalid = validateScenario(appRef.current, appRef.current.teada, locale)
    if (missing.length || invalid) {
      await say({ text: invalid ?? (locale === 'et' ? 'Täida kõigepealt kõik väljad, sealhulgas laenuperiood.' : 'Complete all fields, including the loan term, first.') })
      return
    }
    setBusy(true)
    try {
      const all = await apiRef.current.previewOffers(appRef.current)
      const list = all.filter((offer) => selectedBanks.includes(offer.bankName as Bank))
      const eligible = list.filter(offerPassesChecks)
      if (!eligible.length) {
        await say({
          text: locale === 'et'
            ? 'Ükski näitlik pakkumine ei läbi praegu maksevõime või panga tingimuste kontrolli. Vaata iga pakkumise juures põhjust ja muuda vajaduse korral lähteandmeid.'
            : 'None of the indicative offers currently passes the affordability or simulated bank conditions. Check the reason shown for each offer and adjust your inputs if needed.',
          offers: { list, rec: { bankName: '', score: 0, reasonCodes: [] }, final: true },
        })
        return
      }
      const rec = recommendIndicativeOffers(eligible)!
      const best = eligible.find((offer) => offer.bankName === rec.bankName)!
      setStatus('OffersGenerated')
      await say({
        text: locale === 'et'
          ? `Soovitan ${best.bankName} näidispakkumist intressi (40%), kuumakse (30%) ja kogutagasimakse (30%) võrdluse põhjal. Sina valid lõpliku variandi.`
          : `I recommend the simulated ${best.bankName} option based on interest rate (40%), monthly payment (30%) and total repayment (30%). You make the final choice.`,
        offers: { list, rec, final: true },
      }, 400)
    } catch (error) {
      const text = error instanceof ApiError && error.issues.length
        ? error.issues.map(issueText).join(' ')
        : (error instanceof Error ? error.message : (locale === 'et' ? 'Pakkumisi ei saanud laadida.' : 'Unable to load offers.'))
      await say({ text })
    } finally { setBusy(false) }
  }

  const lastBot = [...chat.msgs].reverse().find((m): m is BotMsg => m.from === 'bot')
  const latestOfferMessage = [...chat.msgs].reverse().find((m): m is BotMsg => m.from === 'bot' && Boolean(m.offers))
  const latestOfferResult = latestOfferMessage?.offers
  const assessedOffer = latestOfferResult?.list.find((offer) => offer.bankName === latestOfferResult.rec.bankName)
    ?? latestOfferResult?.list[0]
  const hasStarted = chat.msgs.some((message) => message.from === 'user')
  const chips = !busy && lastBot && !lastBot.typing && chat.expecting ? fieldChips(chat.expecting) : undefined

  return (
    <div className="mx-auto grid max-w-6xl min-w-0 gap-5 px-3 py-5 pb-24 sm:px-6 lg:grid-cols-[minmax(0,1fr)_340px] lg:gap-6 lg:py-6 lg:pb-10">
      <div className="lg:col-span-2 flex flex-wrap items-center justify-between gap-3 px-1">
        <div>
          <p className="text-xs font-semibold uppercase tracking-[0.14em] text-accent-deep">{locale === 'et' ? 'Sinu kodulaenu teekond' : 'Your mortgage journey'}</p>
          <h1 className="mt-1 font-display text-2xl font-semibold">{locale === 'et' ? 'Räägi oma plaanist' : 'Tell us your plans'}</h1>
          <p className="mt-1 text-sm text-muted">{locale === 'et' ? 'Assistent kogub andmed, selgitab tingimusi ja aitab pakkumisi võrrelda.' : 'Your assistant gathers the details, explains conditions and compares options.'}</p>
        </div>
        <span className="rounded-full border border-accent/15 bg-white px-3 py-2 text-xs text-accent-deep">
          {locale === 'et' ? 'Küsi vabalt ET või EN' : 'Ask freely in ET or EN'}
        </span>
      </div>
      {/* Mobile progress */}
      <div className="sticky top-16 z-10 -mx-4 flex items-center gap-3 border-b border-line bg-canvas/95 px-4 py-3 backdrop-blur lg:hidden">
        <Ring value={known} total={GUEST_REQUIRED.length} size={36} />
        <div className="min-w-0 flex-1">
          <p className="text-sm font-semibold">{locale === 'et' ? 'Eelhindamise andmed' : 'Pre-assessment details'} · {progressPercent}%</p>
          <p className="truncate text-xs text-muted">{missingInputs.length
            ? (locale === 'et' ? 'Järgmisena: ' : 'Next: ') + fieldLabel(missingInputs[0])
            : offersReady ? (locale === 'et' ? 'Pakkumised arvutatud' : 'Offers calculated')
              : (locale === 'et' ? 'Valmis pakkumisi arvutama' : 'Ready to calculate offers')}</p>
          <div role="progressbar" aria-label={locale === 'et' ? 'Andmete sisestamise edenemine' : 'Mortgage details progress'}
            aria-valuenow={known} aria-valuemin={0} aria-valuemax={GUEST_REQUIRED.length}
            className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-line">
            <div className="h-full rounded-full bg-accent transition-all" style={{width: progressPercent + '%'}}/>
          </div>
        </div>
        {complete && (
          <Button className="ml-auto px-4! py-2! text-sm" onClick={() => void genOffers()}>
          {copy.intake.continue} <ArrowRight size={16} />
          </Button>
        )}
      </div>

      {/* Chat */}
      <section className="flex min-h-[70vh] min-w-0 flex-col overflow-hidden rounded-3xl border border-line bg-white shadow-[0_18px_55px_-40px_rgba(15,45,38,0.45)] lg:h-[calc(100vh-8rem)] lg:min-h-0">
        <header className="flex items-center gap-3 border-b border-line px-5 py-4">
          <AgentAvatar id="intake" size={40} />
          <div>
            <p className="font-semibold">{copy.appTitle}</p>
            <p className="text-sm text-muted">{copy.intake.subtitle}</p>
          </div>
 
        </header>

        <div className="flex-1 space-y-5 overflow-y-auto px-5 py-6" aria-live="polite">
          {chat.msgs.map((m) =>
            m.from === 'user' ? (
              <div key={m.id} className="fade-up flex justify-end">
                {m.file ? (
                  <p className="flex max-w-[80%] items-center gap-3 rounded-2xl rounded-br-md bg-ink px-4 py-3 text-white">
                    <FileText size={20} className="shrink-0 opacity-70" />
                    <span className="min-w-0">
                      <span className="block truncate font-medium">{m.file}</span>
                      <span className="block text-xs text-white/60">{m.text}</span>
                    </span>
                  </p>
                ) : (
                  <p className="max-w-[80%] whitespace-pre-line rounded-2xl rounded-br-md bg-ink px-4 py-3 leading-relaxed text-white">{m.text}</p>
                )}
              </div>
            ) : (
              <div key={m.id} className="fade-up flex gap-3">
                <AgentAvatar id="intake" size={32} />
                <div className="min-w-0 max-w-[88%] space-y-3">
                  <div className="whitespace-pre-line rounded-2xl rounded-tl-md bg-canvas px-4 py-3 leading-relaxed">{m.typing ? <Typing /> : m.text}</div>
                  {!!m.found?.length && (
                    <div className="flex flex-wrap gap-1.5">
                      {m.found.map((k) => (
                        <span key={k} className="inline-flex items-center gap-1 rounded-full border border-accent/30 bg-accent-soft px-2.5 py-0.5 text-xs font-medium text-accent-deep">
                          <Check size={12} strokeWidth={3} /> {fieldLabel(k)}
                        </span>
                      ))}
                    </div>
                  )}
                  {m.sim && <SimCard {...m.sim} locale={locale} />}
                   {m.guestSim && <GuestSimCard {...m.guestSim} locale={locale}
                     onApply={(inputs) => void applyWhatIf(inputs)} />}
                  {m.offers && <OffersCard {...m.offers} locale={locale} onChoose={m.offers.final && m.id === latestOfferMessage?.id && Boolean(localStorage.getItem('kl.conversionToken')) ? onChoose : undefined} />}
                  {m.action === 'send' && complete && m.id === lastBot?.id && !busy && <SendCard locale={locale} onSend={sendToBanks} onReview={() => void genOffers()} />}
                  {m.action === 'offers' && m.id === lastBot?.id && (
                    <Button variant="soft" disabled={busy} onClick={() => void genOffers()}>
                      <Sparkles size={17} /> {copy.calculateOffersButton}
                    </Button>
                  )}
                  {m.ask && m.id === lastBot?.id && !busy && docs.find((d) => d.id === m.ask)?.status !== 'verified' && <DropZone doc={docs.find((d) => d.id === m.ask)!} title={documentTitle(m.ask, docs.find((d) => d.id === m.ask)!.title)} locale={locale} onFile={(f) => upload(f, m.ask)} />}
                  {m.action === 'review' && complete && m.id === lastBot?.id && (
                    <Button disabled={busy} onClick={() => void genOffers()}>
                      {copy.reviewButton} <ArrowRight size={17} />
                    </Button>
                  )}
                </div>
              </div>
            ),
          )}
          {pending && !busy && (
            <div className="ml-10 max-w-lg rounded-2xl border border-accent/30 bg-accent-soft/60 p-4">
              <p className="text-sm font-semibold">{locale === 'et' ? 'Kas salvestan need andmed?' : 'Save these details?'}</p>
              <p className="mt-1 text-xs text-muted">{locale === 'et' ? 'Muudatused rakenduvad alles pärast sinu kinnitust.' : 'Nothing changes until you confirm.'}</p>
              <div className="mt-3 flex flex-wrap gap-2">
                <Button className="min-h-10" onClick={() => {
                  const proposed = pending
                  setPending(null)
                  if (proposed) void applyAnswer(proposed.text, proposed.expected, proposed.parsed)
                }}>{locale === 'et' ? 'Kinnita andmed' : 'Confirm details'}</Button>
                <Button variant="soft" onClick={() => { setPending(null); void say({ text: locale === 'et' ? 'Andmeid ei muudetud. Võid kirjutada uue vastuse.' : 'Nothing was changed. You can give a new answer.' }, 120) }}>
                  {locale === 'et' ? 'Muuda vastust' : 'Change answer'}
                </Button>
              </div>
            </div>
          )}
          {busy && !lastBot?.typing && (
            <div className="flex gap-3">
              <AgentAvatar id="intake" size={32} />
              <div className="rounded-2xl rounded-tl-md bg-canvas px-4 py-3"><Typing /></div>
            </div>
          )}
          <div ref={end} />
        </div>

        {chips && chips.length > 0 && (
          <div className="flex flex-wrap gap-2 px-5 pb-3">
            {chips.map((c) => (
              <button key={c} onClick={() => send(c)} className="rounded-full border border-line bg-white px-3.5 py-1.5 text-sm transition hover:border-accent hover:bg-accent-soft hover:text-accent-deep">
                {c}
              </button>
            ))}
          </div>
        )}
        <form
          onSubmit={(e) => {
            e.preventDefault()
            send(draft)
          }}
          className="flex items-center gap-2 border-t border-line p-3"
        >
          <input
            ref={fileInput}
            type="file"
            accept=".pdf,.jpg,.jpeg,.png,.asice,.bdoc"
            className="hidden"
            onChange={(e) => {
              const file = e.target.files?.[0]
              if (file) upload(file, uploadTarget)
              setUploadTarget(undefined)
              e.target.value = ''
            }}
          />
 
          <input value={draft} onChange={(e) => setDraft(e.target.value)} placeholder={copy.intake.write} className="min-w-0 flex-1 rounded-full bg-canvas px-5 py-3.5 outline-none focus:ring-4 focus:ring-accent/15" aria-label={copy.askLabel} />
          <button type="submit" disabled={!draft.trim() || busy} className="grid size-12 place-items-center rounded-full bg-accent text-white transition hover:bg-accent-deep disabled:opacity-40" aria-label={copy.intake.send}>
            <Send size={18} />
          </button>
        </form>
      </section>

      {/* What we know */}
      <aside className="space-y-4 lg:sticky lg:top-24 lg:h-[calc(100vh-8rem)] lg:overflow-y-auto">
        <div className="rounded-3xl border border-line bg-white p-5">
          <div className="flex items-center gap-4">
            <Ring value={known} total={GUEST_REQUIRED.length} size={56} />
            <div className="min-w-0">
              <p className="font-display text-xl">{locale === 'et' ? 'Sinu edusammud' : 'Your progress'}</p>
              <p className="text-sm text-muted">{known}/{GUEST_REQUIRED.length} · {progressPercent}%
                {locale === 'et' ? ' andmetest sisestatud' : ' details completed'}</p>
            </div>
          </div>
          <div role="progressbar" aria-label={locale === 'et' ? 'Andmete sisestamise edenemine' : 'Mortgage details progress'}
            aria-valuenow={known} aria-valuemin={0} aria-valuemax={GUEST_REQUIRED.length}
            className="mt-4 h-2.5 overflow-hidden rounded-full bg-line">
            <div className="h-full rounded-full bg-accent transition-all duration-300"
              style={{width: progressPercent + '%'}}/>
          </div>
          <ol className="mt-4 space-y-2.5">
            {progressGroups.map((group,index) => {
              const done = group.fields.filter(key => isKnown(app,key)).length
              const ready = done === group.fields.length
              return <li key={group.label} className="flex items-center gap-3 rounded-xl bg-canvas/70 px-3 py-2">
                <span className={cx('grid size-7 shrink-0 place-items-center rounded-full text-xs font-bold',
                  ready ? 'bg-accent text-white' : 'bg-white text-accent-deep')}>
                  {ready ? <Check size={16}/> : index+1}
                </span>
                <span className="min-w-0 flex-1 text-sm font-medium">{group.label}</span>
                <span className="text-xs tabular-nums text-muted">{done}/{group.fields.length}</span>
              </li>
            })}
            <li className="flex items-center gap-3 rounded-xl bg-canvas/70 px-3 py-2">
              <span className={cx('grid size-7 shrink-0 place-items-center rounded-full text-xs font-bold',
                offersReady ? 'bg-accent text-white' : 'bg-white text-accent-deep')}>
                {offersReady ? <Check size={16}/> : '3'}
              </span>
              <span className="flex-1 text-sm font-medium">{locale === 'et' ? 'Pankade eelpakkumised' : 'Indicative bank offers'}</span>
              <span className="text-xs text-muted">{offersReady ? (locale === 'et' ? 'Valmis' : 'Ready') :
                missingInputs.length ? (locale === 'et' ? 'Ootel' : 'Pending') : (locale === 'et' ? 'Arvuta' : 'Calculate')}</span>
            </li>
          </ol>
          <p className="mt-4 rounded-xl border border-line px-3 py-2 text-xs leading-relaxed text-muted">
            {missingInputs.length
              ? (locale === 'et' ? 'Järgmine vajalik vastus: ' : 'Next missing detail: ') + fieldLabel(missingInputs[0])
              : offersReady ? (locale === 'et' ? 'Võid võrrelda pakkumisi ja muuta tingimusi.' : 'You can compare offers and explore alternatives.')
                : (locale === 'et' ? 'Kõik andmed olemas. Arvuta nüüd eelpakkumised.' : 'All details collected. Calculate indicative offers now.')}
          </p>
          {isKnown(app, 'kinnisvara_ostu_muugi_hind') && isKnown(app, 'omafinantseering') && (
            <div className="fade-up mt-4 grid grid-cols-2 gap-px overflow-hidden rounded-2xl bg-line">
              <Mini k={locale === 'et' ? 'Laenusumma' : 'Loan amount'} v={eur(app.laenusumma)} />
              <Mini k={locale === 'et' ? 'Kuumakse' : 'Monthly payment'} v={assessedOffer ? eur(assessedOffer.monthlyPayment) : '—'} />
              <Mini k={locale === 'et' ? 'DSTI stressitest' : 'Stress-test DSTI'}
                v={assessedOffer?.affordability?.dstiPercentage == null ? '—' : assessedOffer.affordability.dstiPercentage.toFixed(1) + '%'}
                warn={assessedOffer?.affordability?.isWithinThresholds === false} />
              <Mini k={locale === 'et' ? 'Hinnanguline LTV' : 'Estimated LTV'}
                v={assessedOffer?.affordability?.estimatedLtvPercentage == null ? '—' : assessedOffer.affordability.estimatedLtvPercentage.toFixed(1) + '%'} />
            </div>
          )}
        </div>

        {GROUPS.filter((g) => FIELDS.some((x) => x.group === g && GUEST_REQUIRED.includes(x.key))).map((g) => (
          <div key={g} className="rounded-3xl border border-line bg-white p-5">
            <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-muted">{groupLabel(g)}</p>
            <ul className="divide-y divide-line">
              {FIELDS.filter((x) => x.group === g && GUEST_REQUIRED.includes(x.key)).map((x) => (
                <KnownRow
                  key={x.key}
                  label={fieldLabel(x.key)}
                  value={isKnown(app, x.key) ? localizedValue(x.key, x.show(app)) : null}
                  required={x.required}
                  locale={locale}
                  flash={flash.includes(x.key)}
                  issue={issues.find((i) => i.field.toLowerCase().endsWith(x.api.toLowerCase()))}
                  onEdit={(v) => send(v, x.key)}
                />
              ))}
            </ul>
          </div>
        ))}

        <p className="rounded-2xl bg-accent-soft px-4 py-3 text-sm text-accent-deep">
          {locale === 'et' ? 'Pärast pakkumise valimist saad sisselogida ja lisada dokumendid.' : 'After choosing an offer, you can sign in and upload documents.'}
        </p>

        <Button className="w-full" disabled={!complete || busy} onClick={() => void genOffers()}>
          {copy.calculateOffersButton} <ArrowRight size={18} />
        </Button>
      </aside>
    </div>
  )
}

function DropZone({ doc, title, locale, onFile }: { doc: Doc; title: string; locale: Locale; onFile: (f: File) => void }) {
  const [drag, setDrag] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  return (
    <>
    <button
      type="button"
      onClick={() => input.current?.click()}
      onDragOver={(e) => (e.preventDefault(), setDrag(true))}
      onDragLeave={() => setDrag(false)}
      onDrop={(e) => {
        e.preventDefault()
        setDrag(false)
        const f = e.dataTransfer.files[0]
        if (f) onFile(f)
      }}
      className={cx('fade-up flex w-full items-center gap-4 rounded-2xl border-2 border-dashed px-5 py-4 text-left transition', drag ? 'border-accent bg-accent-soft' : 'border-line bg-white hover:border-accent/60')}
    >
      <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-accent-soft text-accent-deep">
        <UploadCloud size={20} />
      </span>
      <span>
        <span className="block font-semibold">{title}</span>
        <span className="block text-sm text-muted">{locale === 'et' ? 'Lohista fail siia või vali arvutist · PDF, JPG, PNG' : 'Drag a file here or choose one from your computer · PDF, JPG, PNG'}</span>
      </span>
    </button>
    <input ref={input} type="file" accept=".pdf,.jpg,.jpeg,.png,.asice,.bdoc" className="hidden" onChange={(e) => e.target.files?.[0] && onFile(e.target.files[0])} />
    </>
  )
}

function KnownRow({ label, value, required, locale, flash, issue, onEdit }: { label: string; value: string | null; required: boolean; locale: Locale; flash: boolean; issue?: Issue; onEdit: (v: string) => void }) {
  const [editing, setEditing] = useState(false)
  const [v, setV] = useState('')
  return (
    <li className={cx('-mx-2 rounded-xl px-2 py-2.5 transition-colors duration-700', flash && 'bg-accent-soft')}>
      {editing ? (
        <form
          onSubmit={(e) => {
            e.preventDefault()
            if (v.trim()) onEdit(v)
            setEditing(false)
          }}
          className="flex items-center gap-2"
        >
          <span className="w-28 shrink-0 text-sm text-muted">{label}</span>
          <input autoFocus value={v} onChange={(e) => setV(e.target.value)} onBlur={() => setEditing(false)} className="min-w-0 flex-1 rounded-lg border border-accent bg-white px-2 py-1 text-sm outline-none ring-4 ring-accent/15" />
        </form>
      ) : (
        <button onClick={() => (setV(''), setEditing(true))} className="group flex w-full items-center gap-2 text-left" title="Muuda">
          <span className={cx('grid size-5 shrink-0 place-items-center rounded-full', value ? 'bg-accent text-white' : 'border border-dashed border-[#c9c3b5]')}>{value && <Check size={12} strokeWidth={3} />}</span>
          <span className="text-sm text-muted">{label}</span>
          {value ? <span className={cx('ml-auto truncate text-right text-sm font-semibold tabular-nums', flash && 'fade-up')}>{value}</span> : <span className="ml-auto text-sm text-[#a39d90]">{required ? (locale === 'et' ? 'puudu' : 'missing') : (locale === 'et' ? 'valikuline' : 'optional')}</span>}
          <Pencil size={13} className="shrink-0 text-muted opacity-0 transition group-hover:opacity-100" />
        </button>
      )}
      {issue && <p className="mt-1 pl-7 text-xs text-warn">{locale === 'en' ? (EN_ISSUE_TEXT[issue.code] ?? issue.message) : (ISSUE_TEXT[issue.code] ?? issue.message)}</p>}
    </li>
  )
}

function Ring({ value, total, size }: { value: number; total: number; size: number }) {
  const r = size / 2 - 4
  const c = 2 * Math.PI * r
  return (
    <span className="relative grid shrink-0 place-items-center" style={{ width: size, height: size }}>
      <svg width={size} height={size} className="-rotate-90">
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="var(--color-line)" strokeWidth={4} />
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="var(--color-accent)" strokeWidth={4} strokeLinecap="round" strokeDasharray={c} strokeDashoffset={c * (1 - value / total)} className="transition-[stroke-dashoffset] duration-700" />
      </svg>
      {size > 40 && <span className="absolute text-sm font-semibold tabular-nums">{Math.round((value / total) * 100)}%</span>}
    </span>
  )
}

const Mini = ({ k, v, warn }: { k: string; v: string; warn?: boolean }) => (
  <div className="bg-canvas px-3 py-2.5">
    <p className="text-xs text-muted">{k}</p>
    <p className={cx('font-semibold tabular-nums', warn && 'text-warn')}>{v}</p>
  </div>
)

function SendCard({ locale, onSend, onReview }: { locale: Locale; onSend: (b: Bank[]) => void; onReview: () => void }) {
  const [banks, setBanks] = useState<Bank[]>([...BANKS])
  const [agree, setAgree] = useState(false)
  return (
    <div className="fade-up space-y-4 rounded-2xl border border-line bg-white p-4">
      <div className="flex flex-wrap gap-2">
        {BANKS.map((b) => {
          const on = banks.includes(b)
          return (
            <label key={b} className={cx('flex cursor-pointer items-center gap-2 rounded-full border px-3 py-1.5 text-sm transition', on ? 'border-accent bg-accent-soft text-accent-deep' : 'border-line text-muted')}>
              <input type="checkbox" className="size-4 accent-[#2f6b5e]" checked={on} onChange={() => setBanks(on ? banks.filter((x) => x !== b) : [...banks, b])} />
              {b}
            </label>
          )
        })}
      </div>
      <label className="flex items-start gap-2.5 text-sm">
        <input type="checkbox" className="mt-0.5 size-4 accent-[#2f6b5e]" checked={agree} onChange={(e) => setAgree(e.target.checked)} />
        <span>{locale === 'en' ? 'I confirm that the figures are correct and consent to a simulated comparison; no application is sent to real banks.' : 'Kinnitan andmete õigsust ja nõustun näitliku võrdlusega; päris pankadele taotlust ei saadeta.'}</span>
      </label>
      <div className="flex flex-wrap items-center gap-3">
        <Button disabled={!agree || !banks.length} onClick={() => onSend(banks)}>
          <Send size={16} /> {locale === 'en' ? 'Compare demo banks' : 'Võrdle näidispanku'}
        </Button>
        <button onClick={onReview} className="text-sm text-accent-deep underline-offset-4 hover:underline">
          {locale === 'en' ? 'Review details first' : 'Vaata enne andmed üle'}
        </button>
      </div>
    </div>
  )
}

function explainOffer(o: ApiOffer, list: ApiOffer[], recommended: boolean, locale: Locale) {
  if (!offerPassesChecks(o)) {
    return {
      good: [],
      bad: [],
      summary: locale === 'et'
        ? 'See pakkumine ei läbi esialgset sobivuskontrolli. Vaata allpool backend-arvutuse põhjuseid.'
        : 'This offer does not pass the preliminary checks. See the backend assessment reasons below.',
    }
  }
  const others = list.filter((x) => x !== o)
  const compared = list.filter(offerPassesChecks)
  const peers = compared.length ? compared : list
  const minRate = Math.min(...peers.map((x) => x.interestRate))
  const minMonthly = Math.min(...peers.map((x) => x.monthlyPayment))
  const minTotal = Math.min(...peers.map((x) => x.totalRepayment))
  const good: string[] = []
  const bad: string[] = []
  if (o.interestRate === minRate) good.push(locale === 'en' ? `Lowest interest rate (${pct(o.interestRate, 2)}) – less of your monthly payment goes to interest.` : `Madalaim intress (${pct(o.interestRate, 2)}) – iga kuu läheb vähem raha intressiks.`)
  else bad.push(locale === 'en' ? `The interest rate is ${pct(o.interestRate - minRate, 2)} higher than the best offer.` : `Intress on ${pct(o.interestRate - minRate, 2)} kõrgem kui parimal pakkumisel.`)
  if (o.monthlyPayment === minMonthly) good.push(locale === 'en' ? `Lowest monthly payment – ${eur(o.monthlyPayment)} leaves the most room in your budget.` : `Väikseim kuumakse – ${eur(o.monthlyPayment)} jätab eelarvesse kõige rohkem ruumi.`)
  else bad.push(locale === 'en' ? `The monthly payment is ${eur(o.monthlyPayment - minMonthly)} higher than the lowest.` : `Kuumakse on ${eur(o.monthlyPayment - minMonthly)} võrra suurem kui väikseima kuumaksega pakkumisel.`)
  if (o.totalRepayment === minTotal) good.push(locale === 'en' ? `You repay the least over the full loan term: ${eur(o.totalRepayment)}.` : `Kogu laenuperioodi peale maksad kõige vähem tagasi: ${eur(o.totalRepayment)}.`)
  else bad.push(locale === 'en' ? `Over ${o.loanTermYears} years, you repay ${eur(o.totalRepayment - minTotal)} more.` : `${o.loanTermYears} aasta jooksul maksad ${eur(o.totalRepayment - minTotal)} rohkem tagasi.`)
  if (!others.length) good.push(locale === 'en' ? 'This is the only offer received, so there is nothing else to compare.' : 'Ainus saabunud pakkumine, nii et võrdlust teistega pole.')
  const summary = !offerPassesChecks(o)
    ? (locale === 'et' ? 'See pakkumine ei läbi esialgset maksevõime või panga tingimuste kontrolli.' : 'This offer does not pass the preliminary affordability or bank conditions checks.')
    : recommended
    ? (locale === 'en' ? 'This option scored highest on the combined interest, payment and total repayment comparison.' : 'See variant sai intressi, kuumakse ja kogutagasimakse ühises võrdluses kõrgeima tulemuse.')
    : bad.length > good.length
      ? (locale === 'en' ? 'With this offer, you would pay more for the same loan.' : 'Selle pakkumisega maksaksid sama laenu eest rohkem.')
      : (locale === 'en' ? 'A good offer, but slightly more expensive than the recommended one.' : 'Hea pakkumine, aga soovitatust veidi kallim.')
  return { good, bad, summary }
}

function OffersCard({ list, rec, locale, onChoose }: { list: ApiOffer[]; rec: Recommendation; final?: boolean; locale: Locale; onChoose?: (b: Bank) => void }) {
  const sorted = useMemo(() => [...list].sort((a, b) => (a.bankName === rec.bankName ? -1 : b.bankName === rec.bankName ? 1 : a.monthlyPayment - b.monthlyPayment)), [list, rec])
  const [open, setOpen] = useState<string | null>(null)
  const openOffer = sorted.find((o) => o.bankName === open)
  const ex = openOffer && explainOffer(openOffer, list, openOffer.bankName === rec.bankName, locale)
  return (
    <div className="space-y-3 font-sans">
      <p className="text-xs font-medium text-muted">{locale === 'et' ? 'Ainult simulatsioon: Luminori, SEB ja Swedbanki nimed tähistavad näidismudeleid, mitte nende pankade päris pakkumisi.' : 'Simulation only: Luminor, SEB and Swedbank are labels for demonstration models, not real offers from those banks.'}</p>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {sorted.map((o) => {
          const top = o.bankName === rec.bankName
          return (
            <div key={o.bankName} className={cx('flex min-w-0 flex-col rounded-2xl border p-4', top ? 'border-accent bg-accent-soft/50' : 'border-line bg-white', open === o.bankName && 'ring-4 ring-accent/15')}>
              <div className="flex items-center gap-2">
                <span className="grid size-8 place-items-center rounded-lg bg-ink text-sm font-semibold text-white">{o.bankName.charAt(0).toUpperCase()}</span>
                <span className="font-semibold">{o.bankName}</span>
              </div>
              <div className="mt-2 h-6">
                {top && (
                  <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-xs font-semibold text-white">
                    <Award size={12} /> {locale === 'en' ? 'Recommended' : 'Soovitatud'}
                  </span>
                )}
              </div>
              {!offerPassesChecks(o) && <p className="mt-1 text-xs font-semibold text-bad">{locale === 'et' ? 'Ei vasta eelhindamise tingimustele' : 'Does not meet preliminary checks'}</p>}
               <p className="mt-1 text-2xl font-semibold tabular-nums">{eur(o.monthlyPayment)}</p>
              <p className="text-sm text-muted">{locale === 'en' ? 'per month' : 'kuus'}</p>
              <dl className="mt-3 space-y-1 border-t border-line pt-3 text-sm">
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">{locale === 'en' ? 'Interest' : 'Intress'}</dt>
                  <dd className="font-semibold tabular-nums">{pct(o.interestRate, 2)}</dd>
                </div>
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">{locale === 'en' ? 'Total' : 'Kokku'}</dt>
                  <dd className="font-semibold tabular-nums">{eur(o.totalRepayment)}</dd>
                </div>
              </dl>
              {o.affordability?.dstiPercentage != null && (
                <div className="mt-3 border-t border-line pt-2 text-xs text-muted">
                  <span>DSTI: {o.affordability.dstiPercentage.toFixed(1)}% / {o.affordability.dstiLimitPercentage}%</span>
                  <span className="mx-2">·</span>
                  <span>LTV: {o.affordability.estimatedLtvPercentage?.toFixed(1) ?? '—'}%</span>
                </div>
              )}
              <div className="mt-auto flex flex-col gap-2 pt-4">
                <button onClick={() => setOpen(open === o.bankName ? null : o.bankName)} className="inline-flex items-center justify-center gap-1.5 rounded-full border border-line bg-white px-3 py-1.5 text-sm font-semibold text-accent-deep transition hover:border-accent" aria-expanded={open === o.bankName}>
                  <Sparkles size={14} /> {open === o.bankName ? appCopy[locale].hideExplanation : appCopy[locale].why}
                </button>
                {onChoose && (
                  <Button variant={top ? 'primary' : 'soft'} disabled={!offerPassesChecks(o)} className="min-h-11 w-full py-2! text-sm" onClick={() => onChoose(o.bankName as Bank)}>
                    {!offerPassesChecks(o) ? (locale === 'et' ? 'Ei sobi tingimustele' : 'Not eligible') : (locale === 'en' ? 'Choose ' : 'Vali ') + o.bankName}
                  </Button>
                )}
              </div>
            </div>
          )
        })}
      </div>
      {openOffer && ex && (
        <div className="fade-up rounded-2xl border border-line bg-white p-4 text-sm">
          <p className="font-semibold">{locale === 'en' ? `Why ${openOffer.bankName}?` : `Miks ${openOffer.bankName}?`}</p>
          <p className="mt-1 text-muted">{ex.summary}</p>
          {!offerPassesChecks(openOffer) && (
            <ul className="mt-3 space-y-1.5 text-bad">
              {translateAffordabilityReasons(openOffer, locale).map((reason) => <li key={reason}>{reason}</li>)}
            </ul>
          )}
          <ul className="mt-3 space-y-1.5">
            {ex.good.map((g) => (
              <li key={g} className="flex gap-2"><Check size={16} className="mt-0.5 shrink-0 text-accent" strokeWidth={3} />{g}</li>
            ))}
            {ex.bad.map((g) => (
              <li key={g} className="flex gap-2"><span className="mt-0.5 grid size-4 shrink-0 place-items-center rounded-full bg-warn/15 text-xs font-bold text-warn">!</span>{g}</li>
            ))}
          </ul>
        </div>
      )}
    </div>
  )
}

function GuestSimCard({ baseline, simulated, alternatives, inputs, suggestedDownPayment, locale, onApply }: GuestSimulation & {
  locale: Locale
  onApply: (inputs: import('../lib/api').GuestScenarioInputs) => void
}) {
  const en = locale === 'en'
  const money = (n: number) => eur(n)
  const format = (offer: ApiOffer) => ({
    month: money(offer.monthlyPayment),
    total: money(offer.totalRepayment),
    dsti: offer.affordability?.dstiPercentage?.toFixed(1) ?? '—',
    ltv: offer.affordability?.estimatedLtvPercentage?.toFixed(1) ?? '—',
  })
  const renderRows = (results: ApiOffer[], title: string) => (
    <div className="space-y-2">
      <p className="text-sm font-semibold text-accent-deep">{title}</p>
      {results.map((offer) => {
        const before = baseline.find((item) => item.bankName === offer.bankName)
        if (!before) return null
        const a = format(offer)
        const delta = offer.monthlyPayment - before.monthlyPayment
        return <div key={offer.bankName} className="rounded-xl border border-line bg-white p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <strong>{offer.bankName}</strong>
            <span className="tabular-nums font-semibold">{money(before.monthlyPayment)} → {a.month}</span>
          </div>
          <p className="mt-1 text-xs text-muted">
            {en ? 'Monthly change' : 'Kuumakse muutus'}: {delta > 0 ? '+' : delta < 0 ? '−' : ''}{money(Math.abs(delta))}
          </p>
          <div className="mt-2 grid grid-cols-2 gap-2 border-t border-line pt-2 text-xs sm:grid-cols-3">
            <span>{en ? 'Total repayment' : 'Kogutagasimakse'}: <strong>{a.total}</strong></span>
            <span>DSTI: <strong>{a.dsti}%</strong></span>
            <span>LTV: <strong>{a.ltv}%</strong></span>
          </div>
          {!offerPassesChecks(offer) && <p className="mt-2 text-xs font-medium text-bad">
            {translateAffordabilityReasons(offer, locale).join(' ') ||
              (en ? 'Preliminary checks not passed.' : 'Esialgsed tingimused ei ole täidetud.')}
          </p>}
        </div>
      })}
    </div>
  )
  return (
    <div className="space-y-4 rounded-2xl border border-accent/30 bg-accent-soft/40 p-4 text-sm">
      <div>
        <h3 className="font-semibold">{en ? 'What-if comparison (inputs unchanged)' : 'Mis siis, kui? Võrdlus (andmeid ei muudetud)'}</h3>
        <p className="mt-1 text-xs text-muted">{en
          ? 'Backend calculations only. Your original scenario has not changed.'
          : 'Arvutused põhinevad backend-andmetel. Sinu algset stsenaariumi ei muudetud.'}</p>
      </div>
      {renderRows(simulated, en ? 'Alternative scenario' : 'Alternatiivne stsenaarium')}
      {alternatives?.map((option) => <div key={option.loanPeriodYears} className="space-y-2">
        {renderRows(option.offers, en ? option.loanPeriodYears + '-year term' : option.loanPeriodYears + ' aasta pikkune laen')}
        {inputs && <Button variant="soft" className="w-full" onClick={() => onApply({
          ...inputs, loanPeriodYears: option.loanPeriodYears,
        })}>{en ? 'Use ' + option.loanPeriodYears + ' years' : 'Vali ' + option.loanPeriodYears + ' aastat'}</Button>}
      </div>)}
      {suggestedDownPayment != null && <p className="rounded-xl bg-white p-3 text-sm">
        {en ? 'Estimated down payment for the target monthly payment' : 'Hinnanguline sissemakse soovitud kuumakse saavutamiseks'}:
        <strong> {money(suggestedDownPayment)}</strong>
      </p>}
      {inputs && <Button className="w-full" onClick={() => onApply(inputs)}>
        {en ? 'Apply this scenario' : 'Rakenda see stsenaarium'}
      </Button>}
      <p className="text-xs text-muted">{en
        ? 'Indicative simulations are not binding lender offers or loan approvals.'
        : 'Näitlikud arvutused ei ole pankade siduvad pakkumised ega laenuotsused.'}</p>
    </div>
  )
}

function SimCard({ result, base, locale }: { result: Simulation; base: number; locale: Locale }) {
  const best = Math.min(...result.offers.map((o) => o.monthlyPayment))
  const diff = base ? best - base : 0
  return (
    <div className="rounded-2xl border border-dashed border-accent/50 px-4 py-3">
      <p className="text-xs font-semibold uppercase tracking-wider text-accent-deep">{locale === 'en' ? 'What if' : 'Mis siis kui'}</p>
      <div className="mt-2 flex flex-wrap items-baseline gap-x-6 gap-y-1">
        <span>
          <span className="text-sm text-muted">{locale === 'en' ? 'Loan ' : 'Laen '}</span>
          <b className="tabular-nums">{eur(result.loanAmount)}</b>
        </span>
        <span>
          <span className="text-sm text-muted">{locale === 'en' ? 'Best monthly payment ' : 'Parim kuumakse '}</span>
          <b className="tabular-nums">{eur(best)}</b>
        </span>
        {!!base && (
          <span className={cx('text-sm font-medium', diff <= 0 ? 'text-accent-deep' : 'text-warn')}>
            {diff <= 0 ? '−' : '+'}
            {eur(Math.abs(diff))} {locale === 'en' ? 'compared with the current payment' : 'praegusega võrreldes'}
          </span>
        )}
      </div>
    </div>
  )
}

