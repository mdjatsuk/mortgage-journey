import { useState } from 'react'
import { FileUp, Pencil, AlertCircle } from 'lucide-react'
import { Button, Card } from '../../components/ui'
import type { Doc } from '../../data'
import type { Locale } from '../../i18n'
import { localizeDocumentComparison, localizeDocumentWarning } from '../../lib/serverMessages'
import type { DocumentAnalysis } from './documentTypes'

const docLabels: Record<string, Record<Locale, string>> = {
  statement: { et: 'Pangakonto väljavõte', en: 'Bank statement' },
  employment: { et: 'Tööleping', en: 'Employment contract' },
  contract: { et: 'Ostu- või broneerimisleping', en: 'Sale or reservation agreement' },
  valuation: { et: 'Kinnisvara hindamisakt', en: 'Property valuation report' },
}

type Props = {
  locale: Locale
  docs: Doc[]
  busy: boolean
  saved: boolean
  analyses: Record<string, DocumentAnalysis>
  declaredMonthlyIncome: number
  onEditApplicant: () => void
  upload: (document: Doc, file: File) => Promise<void>
  applySuggestedIncome: (analysis: DocumentAnalysis, newValue: string) => Promise<void>
}

export function DocumentUploadCard({ locale, docs, busy, saved, analyses, declaredMonthlyIncome, onEditApplicant, upload, applySuggestedIncome }: Props) {
  const en = locale === 'en'
  const [editingIncomeFor, setEditingIncomeFor] = useState<string | null>(null)
  const [incomeDraft, setIncomeDraft] = useState('')
  const openIncomeEditor = (documentId: string) => {
    setIncomeDraft(String(declaredMonthlyIncome || ''))
    setEditingIncomeFor(documentId)
  }
  return (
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
              <input type="file" aria-label={(en ? 'Upload ' : 'Laadi üles: ') + (docLabels[doc.id]?.[locale] ?? doc.title)} accept=".pdf,.txt,application/pdf,text/plain"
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
          {analysis.comparisonResults.some((comparison) => comparison.fieldPath === 'personalInfo' && comparison.status === 'mismatch') && (
            <div className="mt-3 space-y-2 rounded-xl border border-warn/30 bg-warn-soft p-3 text-sm">
              <p className="flex gap-2 font-semibold text-warn"><AlertCircle size={17} className="mt-0.5 shrink-0" />
                {en ? 'The document name does not match your application.' : 'Dokumendi nimi ei ühti taotluse nimega.'}
              </p>
              <p>{en
                ? 'If your application has a typo, correct your own name below. If this is someone else’s document, upload the right document. Document data will not change your identity automatically.'
                : 'Kui taotluses on kirjaviga, paranda oma nimi. Kui dokument kuulub teisele inimesele, lisa õige dokument. Dokumendi andmed ei muuda sinu isikuandmeid automaatselt.'}</p>
              <Button type="button" variant="soft" disabled={busy} onClick={onEditApplicant}>
                <Pencil size={16} />{en ? 'Edit applicant name' : 'Paranda taotleja nime'}
              </Button>
            </div>
          )}
          {analysis.comparisonResults.some((comparison) => comparison.fieldPath === 'employmentInfo.monthlyNetIncome' && comparison.status === 'mismatch') && (
            <div className="mt-3 space-y-2 rounded-xl border border-line bg-white p-3 text-sm">
              <p className="font-semibold">{en ? 'Your declared net income needs review' : 'Kontrolli deklareeritud netosissetulekut'}</p>
              <p className="text-muted">{en
                ? 'Enter your own correct recurring monthly net income. Documents from different periods can contain different figures. Changing it recalculates simulated offers.'
                : 'Sisesta oma tegelik regulaarne kuine netosissetulek. Eri perioodide dokumendid võivad näidata erinevaid summasid. Muudatus arvutab näidispakkumised uuesti.'}</p>
              {editingIncomeFor === key ? (
                <form className="space-y-3" onSubmit={(event) => {
                  event.preventDefault()
                  const value = Number(incomeDraft)
                  if (!Number.isFinite(value) || value <= 0 || value > 100000) return
                  setEditingIncomeFor(null)
                  void applySuggestedIncome(analysis, String(value))
                }}>
                  <label className="block font-medium">{en ? 'Correct monthly net income (€)' : 'Õige kuine netosissetulek (€)'}
                    <input type="number" inputMode="decimal" min="1" max="100000" step="0.01" required
                      value={incomeDraft} onChange={(event) => setIncomeDraft(event.target.value)}
                      className="mt-1 block min-h-11 w-full rounded-xl border border-line bg-white px-3 py-2" />
                  </label>
                  <div className="flex flex-wrap gap-2">
                    <Button type="submit" disabled={busy || !Number.isFinite(Number(incomeDraft)) || Number(incomeDraft) <= 0 || Number(incomeDraft) > 100000}>
                      {en ? 'Confirm income and recalculate' : 'Kinnita sissetulek ja arvuta uuesti'}
                    </Button>
                    <Button type="button" variant="soft" onClick={() => setEditingIncomeFor(null)}>{en ? 'Cancel' : 'Tühista'}</Button>
                  </div>
                </form>
              ) : (
                <Button type="button" variant="soft" disabled={busy || !saved} onClick={() => openIncomeEditor(key)}>
                  <Pencil size={16} />{en ? 'Edit declared income' : 'Muuda deklareeritud sissetulekut'}
                </Button>
              )}
            </div>
          )}
          {analysis.comparisonResults.some((comparison) => comparison.fieldPath === 'personalInfo' && comparison.status === 'match') && analysis.suggestedChanges.filter((change) => change.fieldPath === 'employmentInfo.monthlyNetIncome').map((change) =>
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
  )
}
