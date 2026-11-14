import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowRight, Award, Check, FileText, Loader2, Paperclip, Pencil, Send, Sparkles, Trash2, UploadCloud } from 'lucide-react'
import { BANKS, DOC_FEEDBACK, answer, type Application, type Bank, type Doc } from '../data'
import { AgentAvatar, Button, Typing, cx } from '../components/ui'
import { calculate, eur, pct, type EuriborState } from '../lib/loan'
import { FIELDS, GROUPS, REQUIRED, extract, field, isKnown, nextQuestion, type FieldKey } from '../lib/extract'
import { ApiError, REASON_TEXT, SECTION_PATH, api as defaultApi, changedSections, getApiToken, toApiSections, type ApiOffer, type Issue, type MortgageApi, type Recommendation, type Sections, type Simulation, type Status } from '../lib/api'
import { appCopy, type Locale } from '../i18n'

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

type BotMsg = { id: number; from: 'bot'; text: string; typing?: boolean; found?: FieldKey[]; offers?: { list: ApiOffer[]; rec: Recommendation; final?: boolean }; sim?: { result: Simulation; base: number }; action?: 'offers' | 'review' | 'send'; ask?: string }
type Msg = { id: number; from: 'user'; text: string; file?: string } | BotMsg
type ChatState = { msgs: Msg[]; expecting: FieldKey | null }

const API_KEY = 'kl.apiId'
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

export function Intake({ locale, app, set, onDone, euribor, docs, setDocs, onDocsStage, onChoose }: Props) {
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
  const [uploadTarget, setUploadTarget] = useState<string | undefined>()
  const id = useRef(Math.max(0, ...chat.msgs.map((m) => m.id)))
  const apiRef = useRef<MortgageApi>(defaultApi)
  const appRef = useRef(app)
  const initialized = useRef(false)
  appRef.current = app
  const end = useRef<HTMLDivElement>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const f = useLoanFigures(app, euribor.rate)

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

  const known = REQUIRED.filter((r) => isKnown(app, r.key)).length
  const fieldsDone = known === REQUIRED.length && issues.length === 0
  const reqDocs: Doc[] = []
  const docsDone = reqDocs.every((d) => d.status === 'verified')
  const nextDoc = reqDocs.find((d) => d.status !== 'verified') ?? docs.find((d) => d.optional && d.status === 'missing')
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
    setIssues(iss)
    return { aid, missing, issues: iss, status: st }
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
    // The intake chat is initialized once; changing language must not erase its history.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const describe = (a: Application, keys: FieldKey[]) => keys.map((k) => `${field(k).label.toLowerCase()} ${field(k).show(a)}`).join(', ')

  const applyAnswer = async (text: string, expecting: FieldKey | null) => {
    const before = appRef.current
    const { patch, found } = extract(text, before, expecting ?? undefined)

    // "Mis siis kui sissemakse oleks 40 000?" → /simulate, stored data untouched
    if (/mis siis kui|kui .{0,30}oleks/i.test(text) && found.length) {
      const aid = await ensureId(before)
      const result = await apiRef.current.simulate(aid, { propertyPrice: patch.kinnisvara_ostu_muugi_hind, downPayment: patch.omafinantseering, loanTermYears: patch.laenu_tahtaeg_aastates })
      await say({ text: locale === 'en'
        ? `I ran the calculation without changing your data. If ${describe({ ...before, ...patch }, found)}:`
        : `Arvutasin läbi – sinu andmeid ma ei muutnud. Kui ${describe({ ...before, ...patch }, found)}:`, sim: { result, base: f.kuumakse } })
      return
    }

    if (!found.length) {
      if (/\?|^(mis|mida|kuidas|miks|what|how|why)\b/i.test(text.trim())) return say({ text: faqAnswer(text) })
      const q = expecting ? field(expecting) : null
      return say({ text: q ? (locale === 'en' ? `I did not quite understand that. ${questionText(expecting!)}` : `Ma ei saanud sellest päris aru. ${questionText(expecting!)}`) : (locale === 'en' ? 'I did not quite understand that. Please clarify your answer.' : 'Ma ei saanud sellest päris aru. Palun täpsusta oma vastust.') })
    }

    const after: Application = { ...before, ...patch, teada: [...new Set([...(before.teada ?? []), ...found])] }
    set({ ...patch, teada: after.teada })
    setFlash(found)
    setTimeout(() => setFlash([]), 1800)

    const res = await sync(before, after).catch(() => null)
    const parts = [`${copy.intake.understood}: ${found.map((key) => `${fieldLabel(key).toLowerCase()} ${localizedValue(key, field(key).show(after))}`).join(', ')}.`]
    const c = calculate({ kinnisvara_maksumus: after.kinnisvara_ostu_muugi_hind, sissemakse_summa: after.omafinantseering, laenu_tahtaeg_aastates: after.laenu_tahtaeg_aastates, laenusaajate_arv: after.kaastaotleja ? 2 : 1, netosissetulek_kuus: after.igakuine_netosissetulek + after.muu_sissetulek, praegused_laenukohustused_kuus: after.praegused_laenumaksed, ulalpeetavate_arv: after.ulalpeetavate_arv, kasutaja_intress: null }, euribor.rate)
    if (isKnown(after, 'kinnisvara_ostu_muugi_hind') && isKnown(after, 'omafinantseering') && (found.includes('kinnisvara_ostu_muugi_hind') || found.includes('omafinantseering')))
      parts.push(`${copy.intake.loanEstimate} ${eur(after.laenusumma)}, ${copy.intake.monthlyPayment} ${eur(c.kuumakse)}.`)
    if (isKnown(after, 'igakuine_netosissetulek') && after.laenusumma > 0 && after.laenusumma > c.maksimaalne_laenusumma && found.some((k) => ['igakuine_netosissetulek', 'kinnisvara_ostu_muugi_hind', 'omafinantseering', 'praegused_laenumaksed'].includes(k)))
      parts.push(`${copy.intake.realisticLoan} ~${eur(c.maksimaalne_laenusumma)}.`)
    res?.issues.forEach((i) => parts.push(issueText(i)))

    const q = nextQuestion(after, res?.missing.length ? res.missing : undefined)
    setChat((c2) => ({ ...c2, expecting: q?.field ?? null }))
    if (REQUIRED.every((r) => isKnown(after, r.key)) && res && !res.issues.length) {
      parts.push(copy.intake.allRequired)
      const extra = q ? `\n\n${locale === 'en' ? 'If you wish, you can also clarify: ' : 'Kui soovid, täpsusta veel: '}${questionText(q.field).charAt(0).toLowerCase()}${questionText(q.field).slice(1)}` : ''
      await say({ text: `${parts.join(' ')}${extra}\n\n${copy.intake.calculateOffers}`, found, action: 'offers' })
      await askDocs()
      return
    }
    await say({ text: parts.join(' ') + (q ? `\n\n${questionText(q.field)}` : ''), found })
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
    const doc = docs.find((d) => d.id === docId)
    if (!doc || busy) return
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: documentTitle(doc.id, doc.title), file: file.name }] }))
    setBusy(true)
    const ok = /\.(pdf|jpe?g|png|asice|bdoc)$/i.test(file.name)
    setDocs((ds) => ds.map((d) => (d.id === doc.id ? { ...d, status: 'checking', fileName: file.name, feedback: undefined } : d)))
    await new Promise((res) => setTimeout(res, 1500))
    const feedback = ok
      ? (locale === 'en'
        ? `${documentTitle(doc.id, doc.title)} looks suitable.`
        : DOC_FEEDBACK[doc.id])
      : (locale === 'en' ? 'This does not appear to be a supported file type. Please add a PDF or image.' : 'See fail ei tundu olevat õiget tüüpi. Palun lisa PDF või pilt.')
    const updated = docs.map((d) => (d.id === doc.id ? { ...d, status: ok ? ('verified' as const) : ('invalid' as const), fileName: file.name, feedback } : d))
    setDocs(() => updated)
    const next = updated.find((d) => !d.optional && d.status !== 'verified')
    try {
      if (!ok) await say({ text: feedback, ask: doc.id }, 400)
      else if (next) await say({ text: `${feedback}\n\n${locale === 'et' ? `Nüüd palun ${documentTitle(next.id, next.title).toLowerCase()}.` : `Next, please add the ${documentTitle(next.id, next.title).toLowerCase()}.`}`, ask: next.id }, 400)
      else if (!fieldsDone) await say({ text: `${feedback}\n\n${locale === 'en' ? 'The documents are ready, but some information is still missing. Please check the details on the right.' : 'Dokumendid on olemas – mõned andmed on veel puudu (vaata paremalt).'}` }, 400)
      else await say({ text: `${feedback}\n\n${locale === 'en'
        ? 'Everything required is ready! You can also add a sale or reservation contract or a valuation report with the paperclip – these are optional.'
        : 'Kõik vajalik on koos! Kui sul on müügi- või broneerimisleping või hindamisakt, võid need lisada kirjaklambriga – see pole kohustuslik.'}\n\n${locale === 'en' ? 'When you are ready, I will send the application to the banks and bring their offers here.' : 'Kui oled valmis, saadan taotluse pankadele ja toon nende pakkumised siia.'}`, action: 'send' }, 400)
    } finally {
      setBusy(false)
    }

  }

  const removeDocument = (docId: string) => {
    if (busy) return
    setDocs((current) => current.map((doc) => doc.id === docId
      ? { ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined }
      : doc))
  }

  // ---- Send to banks → real offers arrive in the chat, user decides here ----

  const sendToBanks = async (banks: Bank[]) => {
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: `${locale === 'en' ? 'Send application' : 'Saada taotlus'}: ${banks.join(', ')}` }] }))
    setBusy(true)
    try {
      await say({ text: locale === 'en'
        ? `I sent the application to ${banks.join(', ')}. Waiting for their responses…`
        : `Saatsin taotluse ${banks.length === 1 ? 'pangale' : 'pankadele'} ${banks.join(', ')}. Ootan vastuseid…` }, 600)
      const aid = await ensureId(appRef.current)
      const all = await apiRef.current.generateOffers(aid)
      const list = all.filter((o) => banks.includes(o.bankName as Bank))
      for (const o of list) await say({ text: locale === 'en'
        ? `${o.bankName} responded: ${pct(o.interestRate, 2)}, monthly payment ${eur(o.monthlyPayment)}.`
        : `${o.bankName} vastas: ${pct(o.interestRate, 2)}, kuumakse ${eur(o.monthlyPayment)}.` }, 1100)
      const rec = await apiRef.current.recommendation(aid)
      const best = list.find((o) => o.bankName === rec.bankName) ?? [...list].sort((a, b) => a.totalRepayment - b.totalRepayment)[0]
      setStatus('OffersGenerated')
      const why = best.bankName === rec.bankName ? rec.reasonCodes.map((r) => REASON_TEXT[r] ?? r).join(', ') || 'parim kogutulemus' : 'madalaim kogukulu'
      await say({ text: locale === 'en'
        ? `All offers have arrived. I recommend ${best.bankName} – ${why}. The decision is yours: choose the bank you would like to continue with.`
        : `Kõik pakkumised on käes. Minu soovitus on ${best.bankName} – ${why}. Otsus on sinu: vali pank, kellega jätkata.`, offers: { list, rec: { ...rec, bankName: best.bankName }, final: true } }, 900)
    } catch {
      await say({ text: locale === 'en' ? 'Sending failed. Please try again.' : 'Saatmine ebaõnnestus. Proovi uuesti.', action: 'send' })
    } finally {
      setBusy(false)
    }
  }

  const send = async (text: string, expecting = chat.expecting) => {
    const t = text.trim()
    if (!t || busy) return
    setDraft('')
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: t }] }))
    setBusy(true)
    try {
      await applyAnswer(t, expecting)
    } finally {
      setBusy(false)
    }
  }

  const genOffers = async () => {
    setBusy(true)
    try {
      const aid = await ensureId(app)
      const list = await apiRef.current.generateOffers(aid)
      const rec = await apiRef.current.recommendation(aid)
      setStatus('OffersGenerated')
      const why = rec.reasonCodes.map((r) => REASON_TEXT[r] ?? r).join(', ') || 'parim kogutulemus'
      await say({ text: locale === 'en'
        ? `I calculated preliminary offers from ${list.length} banks. I recommend ${rec.bankName} – ${why}. I weighted the interest rate (40%), monthly payment (30%), and total repayment (30%).`
        : `Arvutasin ${list.length} panga eelpakkumised. Soovitan ${rec.bankName} – ${why}. Hindasin intressi (40%), kuumakset (30%) ja kogu tagasimakset (30%).\n\nPäris pakkumised teevad pangad pärast dokumente.`, offers: { list, rec } }, 900)
    } catch (e) {
      await say({ text: e instanceof ApiError && e.issues.length ? e.issues.map(issueText).join(' ') : (locale === 'en' ? 'Calculating offers failed. Please try again.' : 'Pakkumiste arvutamine ebaõnnestus. Proovi uuesti.') })
    } finally {
      setBusy(false)
    }
  }

  const lastBot = [...chat.msgs].reverse().find((m): m is BotMsg => m.from === 'bot')
  const chips = !busy && lastBot && !lastBot.typing && chat.expecting ? fieldChips(chat.expecting) : undefined

  return (
    <div className="mx-auto grid max-w-6xl gap-6 px-4 py-6 pb-32 sm:px-8 lg:grid-cols-[minmax(0,1fr)_380px] lg:py-8 lg:pb-12">
      {/* Mobile progress */}
      <div className="sticky top-16 z-10 -mx-4 flex items-center gap-3 border-b border-line bg-canvas/95 px-4 py-3 backdrop-blur lg:hidden">
        <Ring value={known} total={REQUIRED.length} size={36} />
        <span className="text-sm">
          <b>{known}/{REQUIRED.length}</b> {copy.intake.requiredKnown}
        </span>
        {complete && (
          <Button className="ml-auto px-4! py-2! text-sm" onClick={onDone}>
          {copy.intake.continue} <ArrowRight size={16} />
          </Button>
        )}
      </div>

      {/* Chat */}
      <section className="flex min-h-[70vh] flex-col overflow-hidden rounded-3xl border border-line bg-white lg:h-[calc(100vh-8rem)] lg:min-h-0">
        <header className="flex items-center gap-3 border-b border-line px-5 py-4">
          <AgentAvatar id="intake" size={40} />
          <div>
            <p className="font-semibold">{copy.appTitle}</p>
            <p className="text-sm text-muted">{copy.intake.subtitle}</p>
          </div>
          <span className="ml-auto hidden items-center gap-1.5 rounded-full bg-canvas px-3 py-1 text-xs text-muted sm:flex">
            <span className={cx('size-1.5 rounded-full', apiRef.current.kind === 'http' ? 'bg-accent' : 'bg-[#c9a24a]')} />
          </span>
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
                  {m.offers && <OffersCard {...m.offers} locale={locale} onChoose={m.offers.final ? onChoose : undefined} />}
                  {m.action === 'send' && complete && m.id === lastBot?.id && !busy && <SendCard locale={locale} onSend={sendToBanks} onReview={onDone} />}
                  {m.action === 'offers' && status === 'ReadyForOffers' && m.id === lastBot?.id && (
                    <Button variant="soft" disabled={busy} onClick={genOffers}>
                      <Sparkles size={17} /> {copy.intake.calculateOffersButton}
                    </Button>
                  )}
                  {m.ask && m.id === lastBot?.id && !busy && docs.find((d) => d.id === m.ask)?.status !== 'verified' && <DropZone doc={docs.find((d) => d.id === m.ask)!} title={documentTitle(m.ask, docs.find((d) => d.id === m.ask)!.title)} locale={locale} onFile={(f) => upload(f, m.ask)} />}
                  {m.action === 'review' && complete && m.id === lastBot?.id && (
                    <Button disabled={busy} onClick={onDone}>
                      {copy.intake.reviewButton} <ArrowRight size={17} />
                    </Button>
                  )}
                </div>
              </div>
            ),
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
          <button type="button" disabled={busy || !nextDoc} onClick={() => { setUploadTarget(nextDoc?.id); fileInput.current?.click() }} className="grid size-12 shrink-0 place-items-center rounded-full text-muted transition hover:bg-canvas hover:text-ink disabled:opacity-40" aria-label={nextDoc ? `Lisa ${nextDoc.title}` : 'Lisa fail'} title={nextDoc ? `Lisa: ${nextDoc.title}` : 'Kõik dokumendid on lisatud'}>
            <Paperclip size={19} />
          </button>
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
            <Ring value={known} total={REQUIRED.length} size={56} />
            <div>
              <p className="font-display text-xl">{locale === 'et' ? 'Mida me juba teame' : 'What we know so far'}</p>
              <p className="text-sm text-muted">
                {known}/{REQUIRED.length} {locale === 'et' ? 'kohustuslikku' : 'required'} · {status === 'Draft' ? (locale === 'et' ? 'kogume andmeid' : 'collecting data') : status === 'ReadyForOffers' ? (locale === 'et' ? 'valmis pakkumisteks' : 'ready for offers') : (locale === 'et' ? 'pakkumised arvutatud' : 'offers calculated')}
              </p>
            </div>
          </div>
          {isKnown(app, 'kinnisvara_ostu_muugi_hind') && isKnown(app, 'omafinantseering') && (
            <div className="fade-up mt-4 grid grid-cols-2 gap-px overflow-hidden rounded-2xl bg-line">
              <Mini k={locale === 'et' ? 'Laenusumma' : 'Loan amount'} v={eur(app.laenusumma)} />
              <Mini k={locale === 'et' ? 'Kuumakse ~' : 'Monthly payment ~'} v={eur(f.kuumakse)} />
              <Mini k={locale === 'et' ? 'Max laen' : 'Max loan'} v={isKnown(app, 'igakuine_netosissetulek') ? eur(f.maksimaalne_laenusumma) : '—'} warn={isKnown(app, 'igakuine_netosissetulek') && app.laenusumma > f.maksimaalne_laenusumma} />
              <Mini k={locale === 'et' ? 'Intress' : 'Interest'} v={pct(f.efektiivne_intress, 2)} />
            </div>
          )}
        </div>

        {GROUPS.map((g) => (
          <div key={g} className="rounded-3xl border border-line bg-white p-5">
            <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-muted">{groupLabel(g)}</p>
            <ul className="divide-y divide-line">
              {FIELDS.filter((x) => x.group === g).map((x) => (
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

        <div className="rounded-3xl border border-line bg-white p-5">
          <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-muted">{copy.intake.documents}</p>
          <ul className="divide-y divide-line">
            {docs.map((d) => (
              <li key={d.id} className="flex items-center gap-2 py-2.5">
                <span className={cx('grid size-5 shrink-0 place-items-center rounded-full', d.status === 'verified' ? 'bg-accent text-white' : d.status === 'invalid' ? 'bg-bad text-white' : 'border border-dashed border-[#c9c3b5]')}>
                  {d.status === 'verified' && <Check size={12} strokeWidth={3} />}
                  {d.status === 'checking' && <Loader2 size={12} className="animate-spin text-muted" />}
                </span>
                <span className="min-w-0 flex-1 text-sm text-muted">{documentTitle(d.id, d.title)}</span>
                {d.status === 'verified' ? (
                  <span className="flex min-w-0 items-center gap-2">
                    <span className="max-w-32 truncate text-right text-sm font-semibold" title={d.fileName}>{d.fileName}</span>
                    <button
                      type="button"
                      disabled={busy}
                      onClick={() => { setUploadTarget(d.id); fileInput.current?.click() }}
                      className="shrink-0 rounded-full border border-line px-2.5 py-1 text-xs font-medium text-muted transition hover:border-accent hover:text-accent-deep disabled:opacity-40"
                    >
                      {locale === 'et' ? 'Asenda' : 'Replace'}
                    </button>
                    <button
                      type="button"
                      disabled={busy}
                      onClick={(event) => {
                        event.stopPropagation()
                        removeDocument(d.id)
                      }}
                      className="grid size-7 shrink-0 place-items-center rounded-full text-muted transition hover:bg-bad/10 hover:text-bad disabled:opacity-40"
                      aria-label={locale === 'et' ? `Eemalda ${documentTitle(d.id, d.title)}` : `Remove ${documentTitle(d.id, d.title)}`}
                      title={locale === 'et' ? 'Eemalda fail' : 'Remove file'}
                    >
                      <Trash2 size={14} />
                    </button>
                  </span>
                ) : (
                  <button
                    type="button"
                    disabled={busy || d.status === 'checking'}
                    onClick={() => { setUploadTarget(d.id); fileInput.current?.click() }}
                    className={cx('shrink-0 rounded-full border px-3 py-1 text-xs font-medium transition', d.status === 'invalid' ? 'border-bad/40 text-bad hover:bg-bad/10' : 'border-line text-muted hover:border-accent hover:text-accent-deep')}
                  >
                    {d.status === 'checking' ? (locale === 'et' ? 'kontrollin…' : 'checking…') : d.status === 'invalid' ? (locale === 'et' ? 'Proovi uuesti' : 'Try again') : (locale === 'et' ? 'Lisa fail' : 'Add file')}
                  </button>
                )}
              </li>
            ))}
          </ul>
          {!fieldsDone && <p className="mt-2 text-xs text-muted">{locale === 'et' ? 'Dokumendid on vabatahtlikud. Võid need lisada ka kirjaklambriga.' : 'Documents are optional. You can add them with the paperclip.'}</p>}
        </div>

        <Button className="w-full" disabled={!complete} onClick={onDone}>
          {copy.intake.review} <ArrowRight size={18} />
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
      {issue && <p className="mt-1 pl-7 text-xs text-warn">{issueText(issue)}</p>}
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
        <span>{locale === 'en' ? 'I confirm that the information is correct and consent to sending it to the selected banks.' : 'Kinnitan, et andmed on õiged, ja annan nõusoleku nende edastamiseks valitud pankadele.'}</span>
      </label>
      <div className="flex flex-wrap items-center gap-3">
        <Button disabled={!agree || !banks.length} onClick={() => onSend(banks)}>
          <Send size={16} /> {locale === 'en' ? 'Send to banks' : 'Saada pankadele'}
        </Button>
        <button onClick={onReview} className="text-sm text-accent-deep underline-offset-4 hover:underline">
          {locale === 'en' ? 'Review details first' : 'Vaata enne andmed üle'}
        </button>
      </div>
    </div>
  )
}

function explainOffer(o: ApiOffer, list: ApiOffer[], recommended: boolean, locale: Locale) {
  const others = list.filter((x) => x !== o)
  const minRate = Math.min(...list.map((x) => x.interestRate))
  const minMonthly = Math.min(...list.map((x) => x.monthlyPayment))
  const minTotal = Math.min(...list.map((x) => x.totalRepayment))
  const good: string[] = []
  const bad: string[] = []
  if (o.interestRate === minRate) good.push(locale === 'en' ? `Lowest interest rate (${pct(o.interestRate, 2)}) – less of your monthly payment goes to interest.` : `Madalaim intress (${pct(o.interestRate, 2)}) – iga kuu läheb vähem raha intressiks.`)
  else bad.push(locale === 'en' ? `The interest rate is ${pct(o.interestRate - minRate, 2)} higher than the best offer.` : `Intress on ${pct(o.interestRate - minRate, 2)} kõrgem kui parimal pakkumisel.`)
  if (o.monthlyPayment === minMonthly) good.push(locale === 'en' ? `Lowest monthly payment – ${eur(o.monthlyPayment)} leaves the most room in your budget.` : `Väikseim kuumakse – ${eur(o.monthlyPayment)} jätab eelarvesse kõige rohkem ruumi.`)
  else bad.push(locale === 'en' ? `The monthly payment is ${eur(o.monthlyPayment - minMonthly)} higher than the lowest.` : `Kuumakse on ${eur(o.monthlyPayment - minMonthly)} võrra suurem kui odavaimal.`)
  if (o.totalRepayment === minTotal) good.push(locale === 'en' ? `You repay the least over the full loan term: ${eur(o.totalRepayment)}.` : `Kogu laenuperioodi peale maksad kõige vähem tagasi: ${eur(o.totalRepayment)}.`)
  else bad.push(locale === 'en' ? `Over ${o.loanTermYears} years, you repay ${eur(o.totalRepayment - minTotal)} more.` : `${o.loanTermYears} aasta jooksul maksad ${eur(o.totalRepayment - minTotal)} rohkem tagasi.`)
  if (!others.length) good.push(locale === 'en' ? 'This is the only offer received, so there is nothing else to compare.' : 'Ainus saabunud pakkumine, nii et võrdlust teistega pole.')
  const summary = recommended
    ? (locale === 'en' ? 'I recommend this offer because it has the best overall result (interest 40%, monthly payment 30%, total cost 30%).' : 'Soovitan seda, sest kokkuvõttes (intress 40%, kuumakse 30%, kogukulu 30%) on see kõige soodsam.')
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
      <div className="grid gap-3 sm:grid-cols-3">
        {sorted.map((o) => {
          const top = o.bankName === rec.bankName
          return (
            <div key={o.bankName} className={cx('flex flex-col rounded-2xl border p-4', top ? 'border-accent bg-accent-soft/50' : 'border-line bg-white', open === o.bankName && 'ring-4 ring-accent/15')}>
              <div className="flex items-center gap-2">
                <span className="grid size-8 place-items-center rounded-lg bg-ink text-sm font-semibold text-white">{o.bankName.slice(-1)}</span>
                <span className="font-semibold">{o.bankName}</span>
              </div>
              <div className="mt-2 h-6">
                {top && (
                  <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-xs font-semibold text-white">
                    <Award size={12} /> {locale === 'en' ? 'Recommended' : 'Soovitatud'}
                  </span>
                )}
              </div>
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
              <div className="mt-4 flex flex-col gap-2">
                <button onClick={() => setOpen(open === o.bankName ? null : o.bankName)} className="inline-flex items-center justify-center gap-1.5 rounded-full border border-line bg-white px-3 py-1.5 text-sm font-semibold text-accent-deep transition hover:border-accent" aria-expanded={open === o.bankName}>
                  <Sparkles size={14} /> {open === o.bankName ? copy.intake.hideExplanation : copy.intake.why}
                </button>
                {onChoose && (
                  <Button variant={top ? 'primary' : 'soft'} className="py-2! text-sm" onClick={() => onChoose(o.bankName as Bank)}>
                    {locale === 'en' ? 'Choose' : 'Vali'} {o.bankName}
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
