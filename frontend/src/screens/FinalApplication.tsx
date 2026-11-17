import { useEffect, useState } from 'react'
import { ArrowLeft, ArrowRight, Check, CheckCircle2, FileUp, Loader2, ShieldCheck, LockKeyhole, Landmark } from 'lucide-react'
import { Button, Card } from '../components/ui'
import type { Application, Doc } from '../data'
import type { Locale } from '../i18n'
import { localizePropertyType } from '../lib/propertyType'
import { localizeBackendError, localizeDocumentComparison, localizeDocumentWarning, localizeServerIssue } from '../lib/serverMessages'
import { validateContactDetailsFields, type ApplicantField } from '../lib/validate'
import { ApiError, api, displayBankName, getApiToken, toApiSections, type ApiOffer } from '../lib/api'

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
  status: string
  canSubmit: boolean
  personalInfo?: { firstName?: string | null; lastName?: string | null; email?: string | null }
  offers?: ApiOffer[]
  blockingIssues?: { code: string; field?: string | null; message: string }[]
  warnings?: string[]
  selectedOffer?: ApiOffer | null
}
type OfferReassessment = {
  previous: ApiOffer | null
  current: ApiOffer | null
  oldIncome: number
  newIncome: number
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
  const [step, setStep] = useState<0 | 1 | 2>(0)
  const [submitted, setSubmitted] = useState(false)
  const [consent, setConsent] = useState(false)
  const [warningConsent, setWarningConsent] = useState(false)
  const [error, setError] = useState('')
  const [attemptedSave, setAttemptedSave] = useState(false)
  const [touched, setTouched] = useState<Partial<Record<ApplicantField, boolean>>>({})
  const [analyses, setAnalyses] = useState<Record<string, DocumentAnalysis>>({})
  // Non-sensitive document ID mapping survives navigation; extracted facts do not
  // live in browser storage and are fetched again from the owner-checked API.
  const [uploadedIds, setUploadedIds] = useState<Record<string, string>>(() => {
    try {
      const applicationId = localStorage.getItem('kl.apiId')
      return JSON.parse(sessionStorage.getItem('kl.documents.' + applicationId) ?? '{}') as Record<string, string>
    } catch { return {} }
  })
  const [offerReassessment, setOfferReassessment] = useState<OfferReassessment | null>(null)
  const [selectedBank, setSelectedBank] = useState(() => localStorage.getItem('kl.preferredBank') ?? '')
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
  const unreviewedDocuments = docs.some((doc) => doc.status === 'uploaded' && !analyses[doc.id])
  const needsWarningAcknowledgment = Boolean(review?.warnings?.length || unreviewedDocuments || Object.values(analyses).some((a) => a.warnings.length > 0 || a.comparisonResults.some((c) => c.status !== 'match')))


  const request = async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(`${base()}/api/applications/${id}${path}`, {
      ...init,
      headers: { Authorization: `Bearer ${getApiToken()}`, 'Accept-Language': locale, ...(init?.headers ?? {}) },
    })
    const payload = await response.json().catch(() => ({}))
    if (!response.ok) throw new ApiError(response.status, payload.code ?? 'REQUEST_FAILED', payload.message ?? `HTTP ${response.status}`, payload.issues ?? [])
    return payload as T
  }

  const refresh = async () => {
    if (!id || !getApiToken()) return
    try { setReview(await request<ReviewResult>('/review')) }
    catch (failure) { setError(localizeBackendError(failure, locale)) }
  }
  useEffect(() => {
    if (!id || !getApiToken()) return
    let active = true
    void (async () => {
      try {
        const state = await request<ReviewResult>('/review')
        if (!active) return
        setReview(state)
        // Saving a valid application must not be lost on screen navigation or refresh.
        if (state.status === 'Submitted') {
          setSubmitted(true)
          setSaved(true)
        } else if (state.personalInfo?.firstName && state.personalInfo?.lastName &&
                   state.personalInfo?.email) {
          setSaved(true)
        }
        for (const [docKey, documentId] of Object.entries(uploadedIds)) {
          try {
            const detail = await request<{ analysis: DocumentAnalysis | null }>(
              '/documents/' + encodeURIComponent(documentId))
            if (active && detail.analysis)
              setAnalyses((current) => ({ ...current, [docKey]: detail.analysis! }))
          } catch {
            // A deleted or expired mock document does not block the mortgage application.
          }
        }
      } catch (failure) {
        if (active) setError(localizeBackendError(failure, locale))
      }
    })()
    return () => { active = false }
  }, [id])

  useEffect(() => {
    if (id) sessionStorage.setItem('kl.documents.' + id, JSON.stringify(uploadedIds))
  }, [id, uploadedIds])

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
      setOfferReassessment(null)
      set({ ...patch, teada: updated.teada })
      setSaved(true)
      // Early attachments are supported. If already attached, move to review;
      // the documents step remains available from the progress navigation.
      setStep(Object.keys(uploadedIds).length ? 2 : 1)
      await refresh()
      for (const [docKey, documentId] of Object.entries(uploadedIds)) {
        if (pendingAnalysis[docKey]) await analyzeDocument(docKey, documentId)
      }
    } catch (failure) {
      setError(localizeBackendError(failure, locale))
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
      const message = localizeBackendError(failure, locale)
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
    setAnalyses((current) => {
      const next = { ...current }
      delete next[doc.id]
      return next
    })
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
      setError(localizeBackendError(failure, locale))
    } finally { setBusy(false) }
  }

  const applySuggestedIncome = async (analysis: DocumentAnalysis, newValue: string) => {
    const amount = Number(newValue)
    if (!Number.isFinite(amount) || amount <= 0 || amount > 100_000 || busy) return
    setBusy(true)
    setError('')
    try {
      const previous = review?.selectedOffer ?? null
      const originalIncome = app.igakuine_netosissetulek
      const updated: Application = {
        ...app, igakuine_netosissetulek: amount,
        teada: [...new Set([...app.teada, 'igakuine_netosissetulek'])],
      }
      // Income changes invalidate ALL old offers on the server. Commit the
      // confirmed correction before generating any replacement proposals.
      await api.update(id, 'employment', toApiSections(updated).employmentInfo)
      set({ igakuine_netosissetulek: amount, teada: updated.teada })
      const offers = await api.generateOffers(id)
      const chosen = offers.find((offer) =>
        displayBankName(offer.bankName) === selectedBank &&
        offer.isEligible !== false &&
        offer.affordability?.isWithinThresholds !== false &&
        offer.affordability?.isAssessmentComplete !== false)
      if (chosen?.id) await api.selectOffer(id, chosen.id)
      const updatedReview = await request<ReviewResult>('/review')
      setReview(updatedReview)
      setSaved(true)
      setStep(2)
      setOfferReassessment({
        previous,
        current: chosen ?? null,
        oldIncome: originalIncome,
        newIncome: amount,
      })
      // All previous document analyses refer to the original income. Keep their
      // evidence visible, but let backend review mark them stale where appropriate.
      setAnalyses((current) => Object.fromEntries(Object.entries(current).map(([key, value]) => [
        key, value === analysis ? { ...value, suggestedChanges: [] } : value,
      ])))
      if (chosen) {
        onDocumentMessage?.(en
          ? 'Confirmed the updated income. The bank offer and affordability test were recalculated.'
          : 'Kinnitasid uue sissetuleku. Pakkumine ja maksevõime hinnang arvutati uuesti.')
      } else {
        setError(en
          ? 'The updated income no longer qualifies for the selected simulated offer. Please change the scenario or choose another bank.'
          : 'Uue sissetuleku korral ei vasta valitud näidispakkumine enam tingimustele. Muuda stsenaariumi või vali teine pank.')
      }
    } catch (failure) {
      // The backend can have accepted an income update even if a later request
      // fails. Always reload its authoritative state; never display old figures.
      try { await refresh() } catch { /* preserve the original error */ }
      setError(localizeBackendError(failure, locale))
    } finally { setBusy(false) }
  }

  const selectReassessedOffer = async (offer: ApiOffer) => {
    if (!offer.id || busy || offer.isEligible === false ||
        offer.affordability?.isWithinThresholds !== true) return
    setBusy(true)
    setError('')
    try {
      await api.selectOffer(id, offer.id)
      const bank = displayBankName(offer.bankName)
      localStorage.setItem('kl.preferredBank', bank)
      setSelectedBank(bank)
      setOfferReassessment((current) => current ? { ...current, current: offer } : null)
      await refresh()
    } catch (failure) {
      setError(localizeBackendError(failure, locale))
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
      setError(localizeBackendError(failure, locale))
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

  const steps = en
    ? ['Your details', 'Documents', 'Review & submit']
    : ['Sinu andmed', 'Dokumendid', 'Kontroll ja esitamine']
  const descriptions = en
    ? ['Confirm your personal details', 'Attach supporting documents', 'Check everything before submission']
    : ['Kinnita oma isikuandmed', 'Lisa vajalikud dokumendid', 'Kontrolli andmeid enne esitamist']
  const changeStep = (target: 0 | 1 | 2) => {
    if (target > 0 && !saved) return
    setStep(target)
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }
  const euro = (amount: number) => amount.toLocaleString(en ? 'en-GB' : 'et-EE') + ' €'

  return <div className="mx-auto max-w-7xl px-4 pb-24 pt-6 sm:px-8 lg:px-10">
    <header className="mb-7">
      <p className="text-xs font-semibold uppercase tracking-[0.18em] text-accent-deep">
        {en ? 'Mortgage application' : 'Kodulaenu taotlus'}
      </p>
      <div className="mt-2 flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-3xl font-semibold tracking-tight sm:text-4xl">
            {en ? 'Complete your application' : 'Lõpeta laenutaotlus'}
          </h1>
          <p className="mt-2 max-w-2xl text-sm leading-relaxed text-muted sm:text-base">
            {en ? 'Three clear steps. Your information remains under your control.'
              : 'Kolm lihtsat sammu. Sina kontrollid oma andmeid ja kinnitad taotluse.'}
          </p>
        </div>
        {!submitted && <button type="button" onClick={onEdit}
          className="inline-flex items-center gap-2 rounded-full border border-line bg-white px-4 py-2.5 text-sm font-medium text-accent-deep transition hover:bg-accent-soft">
          <ArrowLeft size={16}/>{en ? 'Change mortgage details' : 'Muuda laenuandmeid'}
        </button>}
      </div>
    </header>
    {submitted ? <Card>
      <CheckCircle2 size={32} className="text-accent"/>
      <h2 className="mt-3 text-2xl font-semibold">{en ? 'Demo application recorded' : 'Demotaotlus salvestatud'}</h2>
      <p className="mt-2 text-muted">{en ? 'This is a simulation. No real bank has received an application.' : 'See on simulatsioon. Ühelegi päris pangale taotlust ei saadetud.'}</p>
    </Card> : <>
      <nav aria-label={en ? 'Application steps' : 'Taotluse sammud'}
        className="mb-7 overflow-hidden rounded-[1.6rem] border border-line bg-white px-4 py-5 shadow-sm sm:px-7">
        <div className="flex gap-2 sm:gap-4">
          {steps.map((name, index) => {
            const active = step === index
            const allowed = index === 0 || saved
            const done = index === 0 && saved || index < step
            return <button key={name} type="button" disabled={!allowed}
              aria-current={active ? 'step' : undefined}
              onClick={() => changeStep(index as 0 | 1 | 2)}
              className={`flex min-w-0 flex-1 items-center gap-2 rounded-xl px-1.5 py-2 text-left transition sm:gap-3 sm:px-3 ${active ? 'bg-accent-soft' : allowed ? 'hover:bg-canvas' : 'cursor-not-allowed opacity-45'}`}>
              <span className={`grid size-8 shrink-0 place-items-center rounded-full text-xs font-bold sm:size-10 ${active ? 'bg-accent text-white' : done ? 'bg-accent-soft text-accent-deep' : 'bg-canvas text-muted'}`}>
                {done ? <Check size={18}/> : index + 1}
              </span>
              <span className="min-w-0">
                <span className={`block text-xs font-semibold sm:text-sm ${active ? 'text-accent-deep' : 'text-ink'}`}>{name}</span>
                <span className="hidden text-xs text-muted lg:block">{descriptions[index]}</span>
              </span>
            </button>
          })}
        </div>
        <div className="mt-4 h-1.5 overflow-hidden rounded-full bg-canvas">
          <div className="h-full rounded-full bg-accent transition-all duration-300" style={{width: ((step + 1) / 3 * 100) + '%'}} />
        </div>
      </nav>
      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(265px,330px)]">
        <main className="min-w-0 space-y-5">
          {step === 0 && <>
            <div className="rounded-2xl border border-accent/15 bg-accent-soft/50 p-4 text-sm text-accent-deep">
              <LockKeyhole size={17} className="mr-2 inline"/>
              {en ? 'Enter your contact details securely. Errors appear next to the relevant field.'
                : 'Sisesta oma kontaktandmed turvaliselt. Vigade selgitused ilmuvad iga välja juurde.'}
            </div>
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

            <details open={docs.some((doc) => Boolean(doc.fileName))} className="rounded-2xl border border-line bg-white">
              <summary className="cursor-pointer p-4 text-sm font-semibold text-accent-deep">
                {en ? 'Want to attach files now? (optional)' : 'Soovid dokumendid juba lisada? (valikuline)'}
              </summary>
              <div className="px-3 pb-3">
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
              <strong>{comparison.status === 'match' ? '✓' : '!'}</strong> {localizeDocumentComparison(comparison, locale)}
              {comparison.status === 'mismatch' && <span className="block text-xs text-muted">{en ? 'Application' : 'Taotlus'}: {comparison.applicationValue} · {en ? 'Document' : 'Dokument'}: {comparison.documentValue}</span>}
            </p>)}
          </div>}
          {analysis.suggestedChanges.filter((change) => change.fieldPath === 'employmentInfo.monthlyNetIncome').map((change) =>
            <div key={change.fieldPath} className="mt-3 rounded-xl border border-line bg-white p-3">
              <p className="text-sm">{en ? 'Suggested income correction' : 'Soovitatud sissetuleku parandus'}: <strong>{change.currentValue || '—'} → {change.suggestedValue} €</strong></p>
              <p className="mt-1 text-xs text-muted">{localizeDocumentWarning(change.reason, locale)}</p>
              <Button className="mt-2" disabled={busy} onClick={() => void applySuggestedIncome(analysis, change.suggestedValue)}>
                {en ? 'Confirm and recalculate offer' : 'Kinnita ja arvuta pakkumine uuesti'}
              </Button>
            </div>)}
          {analysis.warnings.length > 0 && <ul className="mt-3 list-disc space-y-1 pl-4 text-xs text-muted">
            {analysis.warnings.map((warning, index) => <li key={index}>{localizeDocumentWarning(warning, locale)}</li>)}
          </ul>}
        </section>)}
        {!saved && <p className="mt-3 text-sm text-muted">{en ? 'Files can be uploaded now; comparison with your application starts after you save personal details.' : 'Faile saad kohe lisada; võrdlus taotlusega algab pärast isikuandmete salvestamist.'}</p>}
      </Card>
              </div>
            </details>
          </>}
          {step === 1 && <>
            <div className="rounded-2xl border border-accent/15 bg-accent-soft/50 p-4 text-sm text-accent-deep">
              <FileUp size={17} className="mr-2 inline"/>
              {en ? 'Add documents now. Automatic analysis is available for income evidence only.'
                : 'Lisa dokumendid. Automaatne analüüs on saadaval ainult sissetuleku tõenditele.'}
            </div>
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
            <div className="flex flex-wrap justify-between gap-3">
              <Button variant="soft" onClick={() => changeStep(0)}><ArrowLeft size={16}/>{en ? 'Back' : 'Tagasi'}</Button>
              <Button onClick={() => changeStep(2)}>{en ? 'Continue to review' : 'Jätka kontrollimisega'}<ArrowRight size={16}/></Button>
            </div>
          </>}
          {step === 2 && <>
            {saved && <p className="inline-flex items-center gap-2 text-sm font-semibold text-accent-deep">
              <CheckCircle2 size={17}/>{en ? 'Details saved' : 'Andmed salvestatud'}
            </p>}
            <div className="rounded-2xl border border-accent/15 bg-accent-soft/50 p-4 text-sm text-accent-deep">
              <ShieldCheck size={17} className="mr-2 inline"/>
              {en ? 'Check your information and acknowledge any document warnings before submission.'
                : 'Kontrolli andmed ja tutvu dokumendihoiatustega enne esitamist.'}
            </div>
      {offerReassessment && <Card>
        <h2 className="text-xl font-semibold">{en ? 'Updated affordability assessment' : 'Uuendatud maksevõime hinnang'}</h2>
        <p className="mt-2 text-sm text-muted">{en
          ? 'Your document correction changed the recorded monthly income. The simulated bank checks have been recalculated.'
          : 'Dokumendi põhjal parandatud netosissetulekuga arvutati näitlikud pangatingimused uuesti.'}</p>
        <div className="mt-3 grid gap-3 sm:grid-cols-2">
          <div className="rounded-xl bg-canvas p-3 text-sm">
            <p className="text-muted">{en ? 'Previous net income' : 'Varasem netosissetulek'}</p>
            <p className="mt-1 text-lg font-semibold">{offerReassessment.oldIncome.toLocaleString(en ? 'en-GB' : 'et-EE')} €</p>
            {offerReassessment.previous && <>
              <p className="mt-2 text-muted">{en ? 'Stress-test DSTI' : 'Stressitesti DSTI'}</p>
              <p className="font-semibold">{offerReassessment.previous.affordability?.dstiPercentage?.toFixed(1) ?? '—'}%</p>
            </>}
          </div>
          <div className="rounded-xl bg-accent-soft p-3 text-sm">
            <p className="text-muted">{en ? 'Corrected net income' : 'Parandatud netosissetulek'}</p>
            <p className="mt-1 text-lg font-semibold">{offerReassessment.newIncome.toLocaleString(en ? 'en-GB' : 'et-EE')} €</p>
            <p className="mt-2 text-muted">{en ? 'Updated stress-test DSTI' : 'Uuendatud stressitesti DSTI'}</p>
            <p className="font-semibold">{offerReassessment.current?.affordability?.dstiPercentage?.toFixed(1) ?? '—'}%</p>
          </div>
        </div>
        {offerReassessment.current ? <>
          <p className="mt-3 text-sm">{en
            ? 'The loan payment may remain unchanged because the property price, term and interest rate have not changed. Eligibility and the stress-test result have been updated.'
            : 'Kuumakse võib jääda samaks, sest laenusumma, periood ja intress ei muutunud. Maksevõime ja sobivus on uuesti kontrollitud.'}</p>
          <p className="mt-2 text-sm font-semibold">{selectedBank}: {euro(offerReassessment.current.monthlyPayment)} / {en ? 'month' : 'kuu'}</p>
        </> : <>
          <p className="mt-3 text-sm font-medium text-bad">{en
            ? 'This simulated offer is no longer eligible after the income correction.'
            : 'Valitud näidispakkumine ei vasta pärast sissetuleku parandust enam tingimustele.'}</p>
          <div className="mt-3 flex flex-wrap gap-2">
            {review?.offers?.filter((offer) =>
              offer.isEligible !== false && offer.affordability?.isWithinThresholds === true)
              .map((offer) => <Button key={offer.id} variant="soft" disabled={busy}
                onClick={() => void selectReassessedOffer(offer)}>
                {en ? 'Choose ' : 'Vali '}{displayBankName(offer.bankName)}
              </Button>)}
            <Button variant="soft" onClick={onEdit}>{en ? 'Adjust mortgage details' : 'Muuda laenuandmeid'}</Button>
          </div>
        </>}
      </Card>}
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><ShieldCheck size={20}/>{en ? 'Review and submit' : 'Kontrolli ja esita'}</h2>
        {saved && review?.blockingIssues?.length
          ? <ul className="mt-3 list-disc pl-5 text-sm text-bad">{review.blockingIssues.map((issue, index) => <li key={index}>{localizeServerIssue(issue, locale)}</li>)}</ul>
          : null}
        {review?.warnings?.length
          ? <ul className="mt-3 list-disc pl-5 text-sm text-muted">{review.warnings.map((warning,index) => <li key={index}>{localizeDocumentWarning(warning, locale)}</li>)}</ul>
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
          {en ? 'Confirm demo application' : 'Kinnita demotaotlus'}
        </Button>
      </Card>
            <div className="flex flex-wrap gap-3">
              <Button variant="soft" onClick={() => changeStep(1)}><ArrowLeft size={16}/>{en ? 'Back to documents' : 'Tagasi dokumentide juurde'}</Button>
              <Button variant="soft" onClick={() => changeStep(0)}>{en ? 'Edit personal details' : 'Muuda isikuandmeid'}</Button>
            </div>
          </>}
        </main>
        <aside className="min-w-0 lg:sticky lg:top-24" aria-label={en ? 'Your mortgage summary' : 'Sinu laenu kokkuvõte'}>
          <div className="overflow-hidden rounded-[1.6rem] border border-[#d5e5da] bg-white shadow-sm">
            <div className="bg-[#e8f2ed] px-5 py-5 sm:px-6">
              <div className="flex items-center gap-3">
                <span className="grid size-11 place-items-center rounded-2xl bg-white/80 text-accent-deep"><Landmark size={22}/></span>
                <div>
                  <p className="text-xs font-semibold uppercase tracking-wider text-accent-deep">
                    {en ? 'Your mortgage at a glance' : 'Sinu kodulaen'}
                  </p>
                  <h2 className="text-lg font-semibold">{selectedBank || (en ? 'Selected offer' : 'Valitud pank')}</h2>
                </div>
              </div>
              <p className="mt-6 text-xs font-medium text-muted">{en ? 'Loan amount' : 'Laenusumma'}</p>
              <p className="mt-1 text-3xl font-semibold tabular-nums text-[#163f32]">{euro(app.laenusumma)}</p>
              <p className="mt-1 text-xs text-muted">{en ? 'Simulated only, not an actual bank offer' : 'Ainult näitlik, mitte panga tegelik pakkumine'}</p>
              {review?.selectedOffer && <div className="mt-4 border-t border-[#c5d9cb] pt-3 text-sm">
                <p className="text-xs text-muted">{en ? 'Current simulated payment' : 'Praegune näitlik kuumakse'}</p>
                <p className="mt-1 text-xl font-semibold">{euro(review.selectedOffer.monthlyPayment)}</p>
                <p className="mt-1 text-xs text-muted">{en ? 'Stress-test DSTI' : 'Stressitesti DSTI'}: {review.selectedOffer.affordability?.dstiPercentage?.toFixed(1) ?? '—'}%</p>
              </div>}
            </div>
            <dl className="grid grid-cols-2 gap-x-4 gap-y-5 px-5 py-6 text-sm sm:px-6">
              {[
                [en ? 'Property price' : 'Kodu hind', euro(app.kinnisvara_ostu_muugi_hind)],
                [en ? 'Down payment' : 'Sissemakse', euro(app.omafinantseering)],
                [en ? 'Term' : 'Periood', app.laenu_tahtaeg_aastates + (en ? ' years' : ' aastat')],
                [en ? 'Property type' : 'Vara tüüp', localizePropertyType(app.kinnisvara_tyyp, locale) || '—'],
                [en ? 'Location' : 'Asukoht', app.asukoht || '—'],
                [en ? 'Net income' : 'Netosissetulek', euro(app.igakuine_netosissetulek)],
                [en ? 'Existing loans' : 'Laenumaksed', euro(app.praegused_laenumaksed)],
              ].map(([label, value]) => <div key={label}>
                <dt className="text-xs text-muted">{label}</dt>
                <dd className="mt-1 font-semibold tabular-nums">{value}</dd>
              </div>)}
            </dl>
            <div className="border-t border-line px-5 py-4 sm:px-6">
              <button type="button" onClick={onEdit} className="inline-flex items-center gap-1.5 text-sm font-semibold text-accent-deep underline underline-offset-4">
                {en ? 'Change scenario or bank' : 'Muuda stsenaariumi või panka'}
                <ArrowRight size={14}/>
              </button>
            </div>
          </div>
          <div className="mt-4 flex gap-2 rounded-2xl bg-white/70 p-4 text-xs leading-relaxed text-muted">
            <ShieldCheck size={18} className="shrink-0 text-accent-deep"/>
            <p>{en ? 'You review the information before any submission. The assistant cannot submit on your behalf.'
              : 'Enne esitamist kontrollid andmed ise. Assistent ei saa taotlust sinu eest esitada.'}</p>
          </div>
        </aside>
      </div>
    </>}
  </div>
}
