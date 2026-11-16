import { useEffect, useState } from 'react'
import { CheckCircle2, FileUp, Loader2, ShieldCheck } from 'lucide-react'
import { Button, Card } from '../components/ui'
import type { Application, Doc } from '../data'
import type { Locale } from '../i18n'
import { api, getApiToken, toApiSections, type ApiOffer } from '../lib/api'

type DocumentResult = { documentId: string }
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

export function FinalApplication({ locale, app, set, docs, setDocs, onEdit, onComplete }: {
  locale: Locale
  app: Application
  set: (patch: Partial<Application>) => void
  docs: Doc[]
  setDocs: (fn: (docs: Doc[]) => Doc[]) => void
  onEdit: () => void
  onComplete: () => void
}) {
  const en = locale === 'en'
  const [review, setReview] = useState<ReviewResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [submitted, setSubmitted] = useState(false)
  const [consent, setConsent] = useState(false)
  const [warningConsent, setWarningConsent] = useState(false)
  const [error, setError] = useState('')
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
  const id = localStorage.getItem('kl.apiId') ?? ''
  const selectedBank = localStorage.getItem('kl.preferredBank') ?? ''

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
  }

  const saveDetails = async () => {
    if (!id || !getApiToken() || busy) return
    setError('')
    if (!details.firstName.trim() || !details.lastName.trim() || !details.birthDate ||
        !details.email.includes('@') || !details.phone.trim() ||
        !details.maritalStatus || !details.employmentType) {
      setError(en ? 'Complete all required fields before continuing.' : 'Jätkamiseks täida kõik kohustuslikud väljad.')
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
      const offer = offers.find((item) => item.bankName === selectedBank && item.isEligible !== false)
      if (!offer?.id) {
        throw new Error(en
          ? 'The chosen offer is unavailable for these details. Go back and choose another offer.'
          : 'Valitud pakkumine ei ole nende andmetega saadaval. Mine tagasi ja vali teine pakkumine.')
      }
      await api.selectOffer(id, offer.id)
      set({ ...patch, teada: updated.teada })
      setSaved(true)
      await refresh()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const upload = async (doc: Doc, file: File) => {
    setError('')
    if (!['application/pdf', 'image/jpeg', 'image/png'].includes(file.type) ||
        file.size > 6 * 1024 * 1024 || file.size === 0) {
      setError(en ? 'Choose a PDF, JPG or PNG file up to 6 MB.' : 'Vali PDF-, JPG- või PNG-fail suurusega kuni 6 MB.')
      return
    }
    setBusy(true)
    setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'checking', fileName: file.name } : d))
    try {
      const form = new FormData()
      form.append('file', file)
      const result = await request<DocumentResult>('/documents', { method: 'POST', body: form })
      setDocs((current) => current.map((d) => d.id === doc.id
        ? { ...d, status: 'uploaded', fileName: file.name, feedback: en ? 'Uploaded.' : 'Fail üles laaditud.' } : d))
      try {
        const analysis = await request<{ analysisStatus: string; warnings: string[] }>(
          '/documents/' + result.documentId + '/analyze', { method: 'POST' })
        const verified = analysis.analysisStatus.toLowerCase() === 'completed' && !analysis.warnings.length
        setDocs((current) => current.map((d) => d.id === doc.id
          ? {
            ...d, status: verified ? 'verified' : 'uploaded',
            feedback: verified ? (en ? 'Analysis completed.' : 'Analüüs lõpetatud.')
              : (en ? 'Uploaded. Review any document warnings.' : 'Fail üles laaditud. Vaata üle dokumendihoiatused.'),
          } : d))
      } catch {
        setDocs((current) => current.map((d) => d.id === doc.id
          ? { ...d, status: 'uploaded', feedback: en ? 'Uploaded; analysis unavailable.' : 'Üles laaditud; analüüs pole saadaval.' } : d))
      }
      await refresh()
    } catch (failure) {
      setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'invalid' } : d))
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const submit = async () => {
    if (!consent || !saved || !review?.canSubmit || busy) return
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

  const field = (label: string, value: string, onChange: (value: string) => void, type = 'text') => (
    <label className="block min-w-0 text-sm font-medium">
      <span className="mb-1.5 block">{label}</span>
      <input className={inputClass} type={type} value={value} required
        onChange={(event) => onChange(event.target.value)} />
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
        </div>
        <button className="mt-4 text-sm font-medium text-accent-deep underline" onClick={onEdit}>
          {en ? 'Change scenario or bank' : 'Muuda stsenaariumi või panka'}
        </button>
      </Card>
      <Card>
        <h2 className="text-xl font-semibold">{en ? 'Personal and employment details' : 'Isiku- ja tööandmed'}</h2>
        <p className="mt-2 text-sm text-muted">{en ? 'Complete these details to continue.' : 'Jätkamiseks täida järgmised andmed.'}</p>
        <div className="mt-5 grid gap-4 sm:grid-cols-2">
          {field(en ? 'First name' : 'Eesnimi', details.firstName, (value) => change({ firstName: value }))}
          {field(en ? 'Last name' : 'Perekonnanimi', details.lastName, (value) => change({ lastName: value }))}
          {field(en ? 'Date of birth' : 'Sünniaeg', details.birthDate, (value) => change({ birthDate: value }), 'date')}
          {field(en ? 'Phone' : 'Telefon', details.phone, (value) => change({ phone: value }), 'tel')}
          {field(en ? 'Email' : 'E-post', details.email, (value) => change({ email: value }), 'email')}
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Marital status' : 'Perekonnaseis'}</span>
            <select value={details.maritalStatus} className={inputClass}
              onChange={(event) => change({ maritalStatus: event.target.value })}>
              {maritalChoices.map(([value, label]) => <option key={value} value={value}>{en ? label : value}</option>)}
            </select>
          </label>
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Employment' : 'Töösuhe'}</span>
            <select value={details.employmentType} className={inputClass}
              onChange={(event) => change({ employmentType: event.target.value })}>
              {employmentChoices.map(([value, label]) => <option key={value} value={value}>{en ? label : value}</option>)}
            </select>
          </label>
          <label className="block text-sm font-medium">
            <span className="mb-1.5 block">{en ? 'Dependants' : 'Ülalpeetavaid'}</span>
            <input className={inputClass} type="number" min={0} max={20} value={details.dependants}
              onChange={(event) => change({ dependants: Number(event.target.value) })}/>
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
        </div>
      </Card>
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><FileUp size={20}/>{en ? 'Supporting documents' : 'Lisadokumendid'}</h2>
        <p className="mt-2 text-sm text-muted">{en ? 'PDF, JPG or PNG · up to 6 MB per file' : 'PDF, JPG või PNG · kuni 6 MB faili kohta'}</p>
        <div className="mt-4 space-y-3">
          {docs.map((doc) => <label key={doc.id}
            className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line p-3 transition hover:border-accent/50">
            <span className="min-w-0">
              <strong>{docLabels[doc.id]?.[locale] ?? doc.title}</strong>
              <span className="block text-sm text-muted">{doc.fileName || (en ? 'No file selected' : 'Fail valimata')}</span>
              {doc.feedback && <span className="block text-xs text-muted">{doc.feedback}</span>}
            </span>
            <span className="inline-flex min-h-10 cursor-pointer items-center rounded-full border border-line px-4 py-2 text-sm font-medium hover:bg-canvas">
              {busy ? (en ? 'Uploading…' : 'Laadin…') : (en ? 'Upload' : 'Laadi üles')}
              <input type="file" accept=".pdf,.jpg,.jpeg,.png,application/pdf,image/jpeg,image/png"
                className="sr-only" disabled={busy || !saved}
                onChange={(event) => { const file = event.target.files?.[0]; if (file) void upload(doc, file); event.currentTarget.value = '' }}/>
            </span>
          </label>)}
        </div>
        {!saved && <p className="mt-3 text-sm text-muted">{en ? 'Save your personal details before uploading files.' : 'Enne failide lisamist salvesta isikuandmed.'}</p>}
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
        {Boolean(review?.warnings?.length) && <label className="mt-3 flex items-start gap-2 text-sm">
          <input type="checkbox" className="mt-1" checked={warningConsent} onChange={(event) => setWarningConsent(event.target.checked)}/>
          {en ? 'I acknowledge the document warnings.' : 'Olen dokumendihoiatustega tutvunud.'}
        </label>}
        <Button className="mt-5 min-h-11"
          disabled={busy || !saved || !consent || !review?.canSubmit || (Boolean(review?.warnings?.length) && !warningConsent)}
          onClick={() => void submit()}>
          {busy ? <Loader2 className="animate-spin" size={18}/> : null}
          {en ? 'Submit application' : 'Esita taotlus'}
        </Button>
      </Card>
    </>}
    {error && <p role="alert" className="rounded-xl border border-bad p-3 text-bad">{error}</p>}
  </div>
}
