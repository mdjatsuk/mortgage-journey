import { useEffect, useState } from 'react'
import { CheckCircle2, FileUp, Loader2, ShieldCheck } from 'lucide-react'
import { Button, Card } from '../components/ui'
import type { Application, Doc } from '../data'
import type { Locale } from '../i18n'
import { api, getApiToken, type ApiOffer } from '../lib/api'

type DocumentResult = { documentId: string; processingStatus?: string }
type ReviewResult = { canSubmit: boolean; blockingIssues?: { message: string }[]; warnings?: string[]; selectedOffer?: ApiOffer }
const base = () => (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')

export function FinalApplication({ locale, app, docs, setDocs, onEdit, onComplete }: {
  locale: Locale; app: Application; docs: Doc[]; setDocs: (fn: (docs: Doc[]) => Doc[]) => void; onEdit: () => void; onComplete: () => void
}) {
  const en = locale === 'en'
  const [review, setReview] = useState<ReviewResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [submitted, setSubmitted] = useState(false)
  const [consent, setConsent] = useState(false)
  const [warningConsent, setWarningConsent] = useState(false)
  const [error, setError] = useState('')
  const id = localStorage.getItem('kl.apiId') ?? ''

  const request = async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(`${base()}/api/applications/${id}${path}`, {
      ...init, headers: { Authorization: `Bearer ${getApiToken()}`, ...(init?.headers ?? {}) },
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

  const upload = async (doc: Doc, file: File) => {
    setError('')
    if (!/\.(pdf|jpe?g|png)$/i.test(file.name) || file.size > 6 * 1024 * 1024 || file.size === 0) {
      setError(en ? 'Choose a PDF, JPG or PNG file up to 6 MB.' : 'Vali PDF-, JPG- või PNG-fail suurusega kuni 6 MB.')
      return
    }
    setBusy(true)
    setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'checking', fileName: file.name } : d))
    try {
      const form = new FormData()
      form.append('file', file)
      const result = await request<DocumentResult>('/documents', { method: 'POST', body: form })
      setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'uploaded', fileName: file.name, feedback: en ? 'Uploaded to the application.' : 'Fail lisati taotlusele.' } : d))
      try {
        await request('/documents/' + result.documentId + '/analyze', { method: 'POST' })
        setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'verified', feedback: en ? 'Analysis completed.' : 'Analüüs lõpetatud.' } : d))
      } catch {
        setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'uploaded', feedback: en ? 'Uploaded; automatic analysis unavailable.' : 'Üles laaditud; automaatne analüüs pole saadaval.' } : d))
      }
      await refresh()
    } catch (failure) {
      setDocs((current) => current.map((d) => d.id === doc.id ? { ...d, status: 'invalid', feedback: undefined } : d))
      setError(failure instanceof Error ? failure.message : String(failure))
    } finally { setBusy(false) }
  }

  const submit = async () => {
    if (!consent || !id || busy) return
    setBusy(true)
    setError('')
    try {
      await request('/submit', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true, acknowledgeDocumentWarnings: warningConsent }) })
      setSubmitted(true)
      onComplete()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : String(failure))
      await refresh()
    } finally { setBusy(false) }
  }

  return <div className="mx-auto max-w-3xl space-y-5 px-4 py-8 pb-28 sm:px-8">
    <h1 className="font-display text-4xl">{en ? 'Complete your application' : 'Lõpeta laenutaotlus'}</h1>
    <p className="text-muted">{en ? 'You are signed in to the demo. Your selected bank and mortgage details are saved in your application.' : 'Oled demokeskkonda sisse logitud. Valitud pank ja laenuandmed on taotluses salvestatud.'}</p>
    {submitted ? <Card><CheckCircle2 size={32} className="text-accent" /><h2 className="mt-3 text-2xl font-semibold">{en ? 'Application submitted' : 'Taotlus esitatud'}</h2><p className="mt-2 text-muted">{en ? 'The backend confirmed your simulated submission. This does not send an application to a real bank.' : 'Backend kinnitas näidistaotluse esitamise. See ei saada taotlust päris panka.'}</p></Card> : <>
      <Card>
        <h2 className="text-xl font-semibold">{en ? 'Application summary' : 'Taotluse kokkuvõte'}</h2>
        <p className="mt-3">{en ? 'Applicant' : 'Taotleja'}: <strong>{app.nimi || '—'}</strong></p>
        <p>{en ? 'Property price' : 'Kinnisvara hind'}: <strong>{app.kinnisvara_ostu_muugi_hind.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
        <p>{en ? 'Loan amount' : 'Laenusumma'}: <strong>{app.laenusumma.toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')} €</strong></p>
        <p>{en ? 'Bank' : 'Pank'}: <strong>{localStorage.getItem('kl.preferredBank') ?? '—'}</strong></p>
        <button className="mt-3 text-sm text-accent-deep underline" onClick={onEdit}>{en ? 'Edit scenario' : 'Muuda stsenaariumi'}</button>
      </Card>
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><FileUp size={20}/>{en ? 'Supporting documents' : 'Lisadokumendid'}</h2>
        <p className="mt-2 text-sm text-muted">{en ? 'Upload files to the backend (PDF, JPG, PNG; max 6 MB). Analysis is advisory. Each file is stored with your application.' : 'Laadi failid backend’i (PDF, JPG, PNG; kuni 6 MB). Analüüs on soovituslik. Failid salvestatakse taotluse juurde.'}</p>
        <div className="mt-4 space-y-3">
          {docs.map(doc => <label key={doc.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line p-3">
            <span className="min-w-0"><strong>{doc.title}</strong><span className="block text-sm text-muted">{doc.fileName || (en ? 'No file yet' : 'Fail puudub')} · {doc.status}</span></span>
            <span className="cursor-pointer rounded-full border border-line px-4 py-2 text-sm">{en ? 'Choose file' : 'Vali fail'}<input type="file" accept=".pdf,.jpg,.jpeg,.png,application/pdf,image/jpeg,image/png" className="sr-only" disabled={busy} onChange={(e) => { const file = e.target.files?.[0]; if(file) void upload(doc,file); e.currentTarget.value = '' }}/></span>
          </label>)}
        </div>
      </Card>
      <Card>
        <h2 className="flex items-center gap-2 text-xl font-semibold"><ShieldCheck size={20}/>{en ? 'Review and submit' : 'Kontrolli ja esita'}</h2>
        {review?.blockingIssues?.length ? <ul className="mt-3 list-disc pl-5 text-sm text-bad">{review.blockingIssues.map((issue, index) => <li key={index}>{issue.message}</li>)}</ul> : null}
        {review?.warnings?.length ? <ul className="mt-3 list-disc pl-5 text-sm text-muted">{review.warnings.map((warning,index) => <li key={index}>{warning}</li>)}</ul> : null}
        <label className="mt-4 flex gap-2"><input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)}/>{en ? 'I confirm that my application information is correct.' : 'Kinnitan, et minu taotluse andmed on õiged.'}</label>
        {Boolean(review?.warnings?.length) && <label className="mt-3 flex gap-2"><input type="checkbox" checked={warningConsent} onChange={(e) => setWarningConsent(e.target.checked)}/>{en ? 'I acknowledge the document warnings.' : 'Olen dokumendihoiatustega tutvunud.'}</label>}
        <Button className="mt-5" disabled={busy || !consent || !review?.canSubmit || (Boolean(review?.warnings?.length) && !warningConsent)} onClick={() => void submit()}>{busy ? <Loader2 className="animate-spin" size={18}/> : null}{en ? 'Submit demo application' : 'Esita näidistaotlus'}</Button>
      </Card>
    </>}
    {error && <p role="alert" className="rounded-xl border border-bad p-3 text-bad">{error}</p>}
  </div>
}
