import { useEffect, useState } from 'react'
import { CheckCircle2, FileUp, Loader2, ShieldCheck } from 'lucide-react'
import { Button, Card } from '../components/ui'
import type { Application, Doc } from '../data'
import type { Locale } from '../i18n'
import { validateContactDetailsFields, type ApplicantField } from '../lib/validate'
import { api, displayBankName, getApiToken, toApiSections, type ApiOffer } from '../lib/api'

type DocumentResult = { documentId: string }
type ExtractedField = { value: string | null; sourceEvidence: string | null; isReliable: boolean }
type DocumentAnalysis = {
  documentId: string; documentType: string; analysisStatus: string
  extractedFields: {
    employeeName: ExtractedField; employerName: ExtractedField; documentPeriod: ExtractedField
    netIncome: { amount: number | null; currency: string | null; period: string | null; sourceEvidence: string | null; isReliable: boolean }
  }
  comparisonResults: { fieldPath: string; status: string; applicationValue: string | null; documentValue: string | null; explanation: string }[]
  suggestedChanges: { fieldPath: string; currentValue: string; suggestedValue: string; reason: string }[]
  warnings: string[]
}
type ReviewResult = {
  canSubmit: boolean
  blockingIssues?: { message: string }[]
  warnings?: string[]
  selectedOffer?: ApiOffer
}
type Details = {
  firstName: string
  lastName: string
  birthDate: string
  email: string
  phone: string
  maritalStatus: string
  dependants: number
  employmentType: string
}
const base = () => (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')
const inputClass = 'min-h-11 w-full min-w-0 rounded-xl border border-line bg-white px-3 py-2.5 outline-none focus:border-accent focus:ring-2 focus:ring-accent/15'
const docLabels: Record<string, Record<Locale, string>> = {
  statement: { et: 'Pangakonto väljavõte', en: 'Bank statement' },
  employment: { et: 'Tööleping', en: 'Employment contract' },
  contract: { et: 'Ostu- või broneerimisleping', en: 'Sale or reservation agreement' },
  valuation: { et: 'Kinnisvara hindamisakt', en: 'Property valuation report' },
}
const employmentChoices = [
  ['Tähtajatu tööleping', 'Permanent employment'],
  ['Tähtajaline tööleping', 'Fixed-term employment'],
  ['FIE', 'Self-employed'],
  ['Ettevõtja', 'Business owner'],
  ['Muu', 'Other'],
] as const
const maritalChoices = [
  ['Vallaline', 'Single'],
  ['Abielus', 'Married'],
  ['Vabaabielus', 'Cohabiting'],
  ['Lahutatud', 'Divorced'],
  ['Lesk', 'Widowed'],
] as const

export function FinalApplication({ locale, app, set, docs, setDocs, onEdit, onComplete, onDocumentMessage }: {
  locale: Locale
  app: Application
  set: (patch: Partial<Application>) => void
  docs: Doc[]
  setDocs: (fn: (docs: Doc[]) => Doc[]) => void
  onEdit: () => void
  onComplete: () => void
  onDocumentMessage?: (message: string) => void
}) {
  const en = locale === 'en'
  const [review, setReview] = useState<ReviewResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [submitted, setSubmitted] = useState(false)
  const [consent, setConsent] = useState(false)
  const [warningConsent, setWarningConsent] = useState(false)
  const [error, setError] = useState('')
  const [attemptedSave, setAttemptedSave] = useState(false)
  const [touched, setTouched] = useState<Partial<Record<ApplicantField, boolean>>>({})
  const [analyses, setAnalyses] = useState<Record<string, DocumentAnalysis>>({})
  const [uploadedIds, setUploadedIds] = useState<Record<string, string>>({})
  const [pendingAnalysis, setPendingAnalysis] = useState<Record<string, boolean>>({})
  const [details, setDetails] = useState<Details>(() => ({
    firstName: app.nimi.split(' ')[0] ?? '',
    lastName: app.nimi.split(' ').slice(1).join(' '),
    birthDate: app.synniaeg || '',
    email: app.email || '',
    phone: app.telefon || '',
    maritalStatus: app.perekonnaseis || 'Vallaline',
    dependants: app.ulalpeetavate_arv || 0,
    employmentType: app.toosuhe || 'Tähtajatu tööleping',
  }))
  const fieldErrors = validateContactDetailsFields(details, locale)
  const showError = (key: ApplicantField) => attemptedSave || touched[key] ? fieldErrors[key] : undefined
  const errorClass = (key: ApplicantField) => showError(key) ? '!border-red-500 !ring-red-200/60 focus:!ring-2' : ''
  const markTouched = (key: ApplicantField) => setTouched((current) => ({ ...current, [key]: true }))
  const id = localStorage.getItem('kl.apiId') ?? ''
  const selectedBank = localStorage.getItem('kl.preferredBank') ?? ''
  const unreviewedDocuments = docs.some((doc) => doc.status === 'uploaded' && !analyses[doc.id])
  const needsWarningAcknowledgment = Boolean(review?.warnings?.length || unreviewedDocuments || Object.values(analyses).some((a) => a.warnings.length > 0 || a.comparisonResults.some((c) => c.status !== 'match')))


  const request = async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(`${base()}/api/applications/${id}${path}`, {
      ...init,
      headers: { Authorization: `Bearer ${getApiToken()}`, ...(init?.headers ?? {}) },
    })
    const payload = await response.json().catch(() => ({}))
    if (!response.ok) throw new Error(payload.message ?? `HTTP ${response.status}`)
    return payload as T
  }

  const refresh = async () => {
    if (!id || !getApiToken()) return
    try { setReview(await request<ReviewResult>('/review')) }
    catch (failure) { setError(failure instanceof Error ? failure.message : String(failure)) }
  }
  useEffect(() => { void refresh() }, [id])

  const change = (patch: Partial<Details>) => {
    setDetails((previous) => ({ ...previous, ...patch }))
    setSaved(false)
    setReview(null)
    setError('')
  }

  const saveDetails = async () => {
    if (!id || !getApiToken() || busy) return
    setError('')
    setAttemptedSave(true)
    const invalid = Object.values(fieldErrors)[0]
    if (invalid) {
      // Move keyboard focus to the first invalid field, with its own error text.
      const firstField = Object.keys(fieldErrors)[0]
      requestAnimationFrame(() => document.getElementById('app-' + firstField)?.focus())
      return
    }
    setBusy(true)
    try {
      const patch: Partial<Application> = {
        nimi: `${details.firstName.trim()} ${details.lastName.trim()}`,
        synniaeg: details.birthDate,
        email: details.email.trim(),
        telefon: details.phone.trim(),
        perekonnaseis: details.maritalStatus,
        ulalpeetavate_arv: details.dependants,
        toosuhe: details.employmentType,
      }
      const known = new Set([
        ...app.teada,
        'eesnimi', 'perenimi', 'synniaeg', 'email', 'telefon',
        'perekonnaseis', 'ulalpeetavate_arv', 'toosuhe',
      ])
      const updated: Application = { ...app, ...patch, teada: [...known] }
      const sections = toApiSections(updated)
      await api.update(id, 'personal-info', sections.personalInfo)
      await api.update(id, 'employment', sections.employmentInfo)
      await api.update(id, 'financial-info', sections.financialInfo)
      await api.update(id, 'property', sections.propertyInfo)
      const offers = await api.generateOffers(id)
      const offer = offers.find((item) => displayBankName(item.bankName) === selectedBank && item.isEligible !== false)
      if (!offer?.id) {
        throw new Error(en
          ? 'The chosen offer is unavailable for these details. Go back and choose another offer.'
          : 'Valitud pakkumine ei ole nende andmetega saadaval. Mine tagasi ja vali teine pakkumine.')
      }
      await api.selectOffer(id, offer.id)
      set({ ...patch, teada: updated.teada })
      setSaved(true)
      await refresh()
      for (const [docKey, documentId] of Object.entries(uploadedIds)) {
        if (pendingAnalysis[docKey]) await analyzeDocument(docKey, documentId)
      }
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const describe = (analysis: DocumentAnalysis) => {
    const fields = analysis.extractedFields
    const kind = analysis.documentType === 'payslip' ? (en ? 'payslip' : 'palgaleht')
      : analysis.documentType === 'employment_confirmation' ? (en ? 'employment confirmation' : 'töötõend')
        : (en ? 'unrecognized document' : 'tuvastamata dokument')
    const name = fields?.employeeName?.value || (en ? 'not found' : 'puudub')
    const income = fields?.netIncome?.amount != null
      ? `${fields.netIncome.amount} ${fields.netIncome.currency ?? ''} / ${fields.netIncome.period ?? ''}`
      : (en ? 'not found' : 'puudub')
    const differences = analysis.comparisonResults.filter((c) => c.status !== 'match')
    return en
      ? `Document recognized: ${kind}. Employee: ${name}. Net income: ${income}. ${differences.length ? `Found ${differences.length} item(s) to review.` : 'Entered values match the extracted evidence where available.'}`
      : `Dokument: ${kind}. Töötaja: ${name}. Netosissetulek: ${income}. ${differences.length ? `Kontrolli ${differences.length} erinevust.` : 'Tuvastatud andmed vastavad võimaluse korral taotlusele.'}`
  }

  const analyzeDocument = async (docKey: string, documentId: string) => {
    try {
      const analysis = await request<DocumentAnalysis>('/documents/' + documentId + '/analyze', { method: 'POST' })
      setAnalyses((current) => ({ ...current, [docKey]: analysis }))
      setPendingAnalysis((current) => ({ ...current, [docKey]: false }))
      const verified = analysis.analysisStatus === 'completed' && analysis.comparisonResults.every((c) => c.status === 'match')
        && analysis.suggestedChanges.length === 0 && analysis.warnings.length === 0
      setDocs((current) => current.map((doc) => doc.id === docKey ? {
        ...doc, status: verified ? 'verified' : 'uploaded',
        feedback: analysis.analysisStatus === 'unsupported_document'
          ? (en ? 'Uploaded; this document type cannot be analyzed.' : 'Fail üles laaditud; seda dokumendiliiki ei saa analüüsida.')
          : (en ? 'Analysis available below.' : 'Analüüsi tulemused on allpool.'),
      } : doc))
      onDocumentMessage?.(describe(analysis))
    } catch (failure) {
      const message = failure instanceof Error ? failure.message : String(failure)
      setPendingAnalysis((current) => ({ ...current, [docKey]: false }))
      setDocs((current) => current.map((doc) => doc.id === docKey ? {
        ...doc, status: 'uploaded', feedback: en ? 'Uploaded; AI analysis unavailable.' : 'Fail üles laaditud; AI-analüüs ei ole saadaval.',
      } : doc))
      onDocumentMessage?.(en ? 'The document was uploaded, but automatic analysis is unavailable.' : 'Dokument laaditi üles, kuid automaatne analüüs ei ole saadaval.')
      setError(message)
    }
    await refresh()
  }

  const upload = async (doc: Doc, file: File) => {
    setError('')
    if (!['application/pdf', 'text/plain'].includes(file.type) ||
        file.size > 5 * 1024 * 1024 || file.size === 0) {
      setError(en ? 'Choose a text-based PDF or TXT file up to 5 MB.' : 'Vali tekstipõhine PDF või TXT, kuni 5 MB.')
      return
    }
    setBusy(true)
    setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'checking', fileName: file.name } : d))
    try {
      const form = new FormData()
      form.append('file', file)
      const result = await request<DocumentResult>('/documents', { method: 'POST', body: form })
      setUploadedIds((current) => ({ ...current, [doc.id]: result.documentId }))
      setDocs((current) => current.map((d) => d.id === doc.id ? {
        ...d, status: 'uploaded', fileName: file.name,
        feedback: saved ? (en ? 'Uploaded.' : 'Fail üles laaditud.')
          : (en ? 'Uploaded. AI comparison starts after saving your details.' : 'Fail üles laaditud. AI-võrdlus algab pärast andmete salvestamist.'),
      } : d))
      if (saved) await analyzeDocument(doc.id, result.documentId)
      else {
        setPendingAnalysis((current) => ({ ...current, [doc.id]: true }))
        onDocumentMessage?.(en ? `${file.name} uploaded. Save your personal details to compare it with your application.` : `Fail ${file.name} lisatud. Salvesta isikuandmed, et saaksin seda taotlusega võrrelda.`)
      }
    } catch (failure) {
      setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'invalid' } : d))
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const applySuggestedIncome = async (analysis: DocumentAnalysis, newValue: string) => {
    const amount = Number(newValue)
    if (!Number.isFinite(amount) || amount <= 0 || amount > 100_000 || busy) return
    setBusy(true)
    setError('')
    try {
      const updated: Application = {
        ...app, igakuine_netosissetulek: amount,
        teada: [...new Set([...app.teada, 'igakuine_netosissetulek'])],
      }
      const employment = toApiSections(updated).employmentInfo
      await api.update(id, 'employment', employment)
      const offers = await api.generateOffers(id)
      const chosen = offers.find((offer) => displayBankName(offer.bankName) === selectedBank && offer.isEligible !== false)
      if (!chosen?.id) throw new Error(en ? 'Your selected offer is no longer eligible after the correction.' : 'Valitud pakkumine ei ole pärast parandust enam sobiv.')
      await api.selectOffer(id, chosen.id)
      set({ igakuine_netosissetulek: amount, teada: updated.teada })
      setAnalyses((current) => Object.fromEntries(Object.entries(current).map(([key, value]) => [
        key, value === analysis ? { ...value, suggestedChanges: [] } : value,
      ])))
      onDocumentMessage?.(en ? `Confirmed and updated monthly net income to ${amount} EUR. The offer was recalculated.` : `Kinnitasid netosissetuleku ${amount} €. Pakkumine arvutati uuesti.`)
      await refresh()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const submit = async () => {
    if (!consent || !saved || !review?.canSubmit || (needsWarningAcknowledgment && !warningConsent) || busy) return
    setBusy(true)
    setError('')
    try {
      await request('/submit', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ confirmed: true, acknowledgeDocumentWarnings: warningConsent }),
      })
      setSubmitted(true)
      onComplete()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : String(failure))
      await refresh()
    } finally { setBusy(false) }
  }

  const field = (key: 'firstName' | 'lastName' | 'birthDate' | 'email' | 'phone', label: string, type = 'text') => (
    <label className="block min-w-0 text-sm font-medium">
      <span className="mb-1.5 block">{label}</span>
      <input
        id={'app-' + key}
        aria-invalid={Boolean(showError(key))}
        aria-describedby={showError(key) ? `${key}-error` : undefined}
        className={`${inputClass} ${errorClass(key)}`}
        type={type} value={details[key]} required
        onBlur={() => markTouched(key)}
        onChange={(event) => change({ [key]: event.target.value })}
      />
      {showError(key) && <span id={`${key}-error`} role="alert" className="mt-1.5 block text-xs font-medium text-red-700">{showError(key)}</span>}
    </label>
  )

  return <div className="mx-auto max-w-3xl space-y-5 px-4 py-7 pb-28 sm:px-8">
    <h1 className="font-display text-3xl sm:text-4xl">{en ? 'Complete your application' : 'Lõpeta laenutaotlus'}</h1>
    <p className="text-muted">{en
      ? 'Confirm your details, upload supporting documents and submit your application.'
      : 'Kinnita oma andmed, lisa vajalikud dokumendid ja esita taotlus.'}</p>
    {submitted ? <Card>
      <CheckCircle2 size={32} className="text-accent" />
      <h2 className="mt-3 text-2xl font-semibold">{en ? 'Application submitted' : 'Taotlus esitatud'}</h2>
      <p className="mt-2 text-muted">{en ? 'Your application has been recorded.' : 'Sinu taotlus on salvestatud.'}</p>
    </Card> : <>
      <Card>
        <h2 className="text-xl font-semibold">{en ? 'Your mortgage' : 'Sinu kodulaen'}</h2>
        <div className="mt-4 grid gap-3 text-sm sm:grid-cols-2">
          <p>{en ? 'Property price' : 'Kinnisvara hind'}: <strong>{app.kinnisvara_ostu_muugi_hind.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
          <p>{en ? 'Loan amount' : 'Laenusumma'}: <strong>{app.laenusumma.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
          <p>{en ? 'Selected bank' : 'Valitud pank'}: <strong>{selectedBank || '—'}</strong></p>
          <p>{en ? 'Term' : 'Periood'}: <strong>{app.laenu_tahtaeg_aastates} {en ? 'years' : 'aastat'}</strong></p>
          <p>{en ? 'Down payment' : 'Sissemakse'}: <strong>{app.omafinantseering.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
          <p>{en ? 'Property type' : 'Vara tüüp'}: <strong>{app.kinnisvara_tyyp || '—'}</strong></p>
          <p>{en ? 'Location' : 'Asukoht'}: <strong>{app.asukoht || '—'}</strong></p>
          <p>{en ? 'Net monthly income' : 'Igakuine netosissetulek'}: <strong>{app.igakuine_netosissetulek.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
          <p>{en ? 'Existing monthly loan payments' : 'Olemasolevad laenumaksed'}: <strong>{app.praegused_laenumaksed.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
          {app.teada.includes('muu_sissetulek') && <p>{en ? 'Other monthly income' : 'Muu igakuine sissetulek'}: <strong>{app.muu_sissetulek.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>}
        </div>
        <button className="mt-4 text-sm font-medium text-accent-deep underline" onClick={onEdit}>
          {en ? 'Change scenario or bank' : 'Muuda stsenaariumi või panka'}
        </button>
      </Card>
      <Card>
        <h2 className="text-xl font-semibold">{en ? 'Personal and employment details' : 'Isiku- ja tööandmed'}</h2>
        <p className="mt-2 text-sm text-muted">{en ? 'Complete these details to continue.' : 'Jätkamiseks täida järgmised andmed.'}</p>
        <div className="mt-5 grid gap-4 sm:grid-cols-2">
          {field('firstName', en ? 'First name' : 'Eesnimi')}
          {field('lastName', en ? 'Last name' : 'Perekonnanimi')}
          {field('birthDate', en ? 'Date of birth' : 'Sünniaeg', 'date')}
          {field('phone', en ? 'Phone' : 'Telefon', 'tel')}
          {field('email', en ? 'Email' : 'E-post', 'email')}
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Marital status' : 'Perekonnaseis'}</span>
            <select value={details.maritalStatus} className={`${inputClass} ${errorClass('maritalStatus')}`}
              aria-invalid={Boolean(showError('maritalStatus'))}
              onBlur={() => markTouched('maritalStatus')}
              onChange={(event) => change({ maritalStatus: event.target.value })}>
              {maritalChoices.map(([value, label]) => <option key={value} value={value}>{en ? label : value}</option>)}
            </select>
            {showError('maritalStatus') && <span role="alert" className="mt-1 block text-xs text-red-700">{showError('maritalStatus')}</span>}
          </label>
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Employment' : 'Töösuhe'}</span>
            <select value={details.employmentType} className={`${inputClass} ${errorClass('employmentType')}`}
              aria-invalid={Boolean(showError('employmentType'))}
              onBlur={() => markTouched('employmentType')}
              onChange={(event) => change({ employmentType: event.target.value })}>
              {employmentChoices.map(([value, label]) => <option key={value} value={value}>{en ? label : value}</option>)}
            </select>
            {showError('employmentType') && <span role="alert" className="mt-1 block text-xs text-red-700">{showError('employmentType')}</span>}
          </label>
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Dependants' : 'Ülalpeetavaid'}</span>
            <input className={`${inputClass} ${errorClass('dependants')}`} type="number" min={0} max={20}
              aria-invalid={Boolean(showError('dependants'))} onBlur={() => markTouched('dependants')} value={details.dependants}
              onChange={(event) => change({ dependants: Number(event.target.value) })}/>
            {showError('dependants') && <span role="alert" className="mt-1 block text-xs text-red-700">{showError('dependants')}</span>}
          </label>
        </div>
        <div className="mt-5 flex flex-wrap items-center gap-3">
          <Button disabled={busy} onClick={() => void saveDetails()}>
            {busy ? <Loader2 size={16} className="animate-spin"/> : null}
            {en ? 'Save and continue' : 'Salvesta ja jätka'}
          </Button>
          {saved && <span className="inline-flex items-center gap-1.5 text-sm text-accent-deep">
            <CheckCircle2 size={17}/>{en ? 'Details saved' : 'Andmed salvestatud'}
          </span>}
          {error && <p role="alert" className="w-full rounded-xl border border-red-400 p-3 text-sm text-red-700">{error}</p>}
        </div>
      </Card>
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><FileUp size={20}/>{en ? 'Supporting documents' : 'Lisadokumendid'}</h2>
        <p className="mt-2 text-sm text-muted">{en ? 'Text-based PDF or TXT · up to 5 MB' : 'Tekstipõhine PDF või TXT · kuni 5 MB'}</p>
        <p className="mt-2 text-sm text-muted">{en
          ? 'AI can analyze payslips and employer income confirmations. Bank statements, purchase contracts and valuation reports are accepted as attachments but are not automatically verified.'
          : 'AI analüüsib palgalehti ja tööandja palgatõendeid. Konto väljavõtted, ostulepingud ja hindamisaktid saab lisada, kuid neid automaatselt ei kontrollita.'}</p>
        <div className="mt-4 space-y-3">
          {docs.map((doc) => <label key={doc.id}
            className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line p-3 transition hover:border-accent/50">
            <span className="min-w-0">
              <strong>{docLabels[doc.id]?.[locale] ?? doc.title}</strong>
              <span className="block text-xs text-muted">{doc.id === 'employment'
                ? (en ? 'AI review for payslips and salary confirmations' : 'AI-kontroll palgalehtedele ja palgatõenditele')
                : (en ? 'Attachment only · manual review' : 'Lisa · vajalik käsitsi kontroll')}</span>
              <span className="block text-sm text-muted">{doc.fileName || (en ? 'No file selected' : 'Fail valimata')}</span>
              {doc.feedback && <span className="block text-xs text-muted">{doc.feedback}</span>}
            </span>
            <span className="inline-flex min-h-10 cursor-pointer items-center rounded-full border border-line px-4 py-2 text-sm font-medium hover:bg-canvas">
              {busy ? (en ? 'Uploading…' : 'Laadin…') : (en ? 'Upload' : 'Laadi üles')}
              <input type="file" accept=".pdf,.txt,application/pdf,text/plain"
                className="sr-only" disabled={busy}
                onChange={(event) => { const file = event.target.files?.[0]; if (file) void upload(doc, file); event.currentTarget.value = '' }}/>
            </span>
          </label>)}
        </div>
        {Object.entries(analyses).map(([key, analysis]) => <section key={key} className="mt-4 rounded-2xl border border-line bg-canvas p-4" aria-label={en ? 'Document analysis' : 'Dokumendianalüüs'}>
          <h3 className="font-semibold">{en ? 'AI document review' : 'AI dokumendikontroll'} · {docLabels[key]?.[locale] ?? key}</h3>
          <p className="mt-1 text-sm text-muted">{en ? 'Document type' : 'Dokumendi tüüp'}: {analysis.documentType === 'payslip' ? (en ? 'Payslip' : 'Palgaleht')
              : analysis.documentType === 'employment_confirmation' ? (en ? 'Employer income confirmation' : 'Tööandja palgatõend')
              : (en ? 'Not automatically supported' : 'Automaatne analüüs pole toetatud')}</p>
          {['payslip', 'employment_confirmation'].includes(analysis.documentType) && <dl className="mt-3 grid gap-2 text-sm sm:grid-cols-2">
            <div><dt className="text-muted">{en ? 'Employee' : 'Töötaja'}</dt><dd>{analysis.extractedFields.employeeName.value ?? '—'}</dd></div>
            <div><dt className="text-muted">{en ? 'Employer' : 'Tööandja'}</dt><dd>{analysis.extractedFields.employerName.value ?? '—'}</dd></div>
            <div><dt className="text-muted">{en ? 'Period' : 'Periood'}</dt><dd>{analysis.extractedFields.documentPeriod.value ?? '—'}</dd></div>
            <div><dt className="text-muted">{en ? 'Net income' : 'Netosissetulek'}</dt><dd>{analysis.extractedFields.netIncome.amount == null ? '—' : `${analysis.extractedFields.netIncome.amount} ${analysis.extractedFields.netIncome.currency ?? ''} / ${analysis.extractedFields.netIncome.period ?? ''}`}</dd></div>
          </dl>}
          {analysis.comparisonResults.length > 0 && <div className="mt-3 space-y-2 border-t border-line pt-3">
            {analysis.comparisonResults.map((comparison) => <p key={comparison.fieldPath} className="text-sm">
              <strong>{comparison.status === 'match' ? '✓' : '!'}</strong> {comparison.explanation}
              {comparison.status === 'mismatch' && <span className="block text-xs text-muted">{en ? 'Application' : 'Taotlus'}: {comparison.applicationValue} · {en ? 'Document' : 'Dokument'}: {comparison.documentValue}</span>}
            </p>)}
          </div>}
          {analysis.suggestedChanges.filter((change) => change.fieldPath === 'employmentInfo.monthlyNetIncome').map((change) =>
            <div key={change.fieldPath} className="mt-3 rounded-xl border border-line bg-white p-3">
              <p className="text-sm">{en ? 'Suggested income correction' : 'Soovitatud sissetuleku parandus'}: <strong>{change.currentValue || '—'} → {change.suggestedValue} €</strong></p>
              <p className="mt-1 text-xs text-muted">{change.reason}</p>
              <Button className="mt-2" disabled={busy} onClick={() => void applySuggestedIncome(analysis, change.suggestedValue)}>
                {en ? 'Confirm and recalculate offer' : 'Kinnita ja arvuta pakkumine uuesti'}
              </Button>
            </div>)}
          {analysis.warnings.length > 0 && <ul className="mt-3 list-disc space-y-1 pl-4 text-xs text-muted">
            {analysis.warnings.map((warning, index) => <li key={index}>{warning}</li>)}
          </ul>}
        </section>)}
        {!saved && <p className="mt-3 text-sm text-muted">{en ? 'Files can be uploaded now; comparison with your application starts after you save personal details.' : 'Faile saad kohe lisada; võrdlus taotlusega algab pärast isikuandmete salvestamist.'}</p>}
      </Card>
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><ShieldCheck size={20}/>{en ? 'Review and submit' : 'Kontrolli ja esita'}</h2>
        {saved && review?.blockingIssues?.length
          ? <ul className="mt-3 list-disc pl-5 text-sm text-bad">{review.blockingIssues.map((issue, index) => <li key={index}>{issue.message}</li>)}</ul>
          : null}
        {review?.warnings?.length
          ? <ul className="mt-3 list-disc pl-5 text-sm text-muted">{review.warnings.map((warning,index) => <li key={index}>{warning}</li>)}</ul>
          : null}
        <label className="mt-4 flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-1" checked={consent} onChange={(event) => setConsent(event.target.checked)}/>
          {en ? 'I confirm that my application information is correct.' : 'Kinnitan, et minu taotluse andmed on õiged.'}
        </label>
        {unreviewedDocuments && <p className="mt-3 text-sm text-muted">{en ? 'One or more uploaded documents have not been analyzed. Confirm that you have reviewed them before submitting.' : 'Ühte või mitut dokumenti ei saanud analüüsida. Vaata need enne esitamist ise üle.'}</p>}
        {needsWarningAcknowledgment && <label className="mt-3 flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-1" checked={warningConsent} onChange={(event) => setWarningConsent(event.target.checked)}/>
          {en ? 'I acknowledge the document warnings.' : 'Olen dokumendihoiatustega tutvunud.'}
        </label>}
        <Button className="mt-5 min-h-11"
          disabled={busy || !saved || !consent || !review?.canSubmit || (needsWarningAcknowledgment && !warningConsent)}
          onClick={() => void submit()}>
          {busy ? <Loader2 className="animate-spin" size={18}/> : null}
          {en ? 'Submit application' : 'Esita taotlus'}
        </Button>
      </Card>
    </>}
  </div>
}
