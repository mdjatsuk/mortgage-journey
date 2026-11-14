import { useState } from 'react'
import { Pencil, Send, ShieldCheck } from 'lucide-react'
import { BANKS, type Application, type Bank, type Doc } from '../data'
import { Button, Card, cx } from '../components/ui'
import { appCopy, type Locale } from '../i18n'
import { eur } from '../lib/loan'

export function Review({ app, docs, onEdit, onSend, locale }: { app: Application; docs: Doc[]; onEdit: () => void; onSend: (banks: Bank[]) => void; locale: Locale }) {
  const copy = appCopy[locale]
  const labels = locale === 'et'
    ? { propertyLoan: 'Vara ja laen', property: 'Vara', price: 'Hind', downPayment: 'Sissemakse', amount: 'Laenusumma', term: 'Periood', workIncome: 'Töö ja sissetulek', employment: 'Töösuhe', income: 'Netosissetulek', otherIncome: 'Muu sissetulek', obligations: 'Kohustused', payments: 'Laenumaksed kuus', cardLimit: 'Krediitkaardi limiit', personal: 'Isiklik', name: 'Nimi', birthDate: 'Sünniaeg', marital: 'Perekonnaseis', dependants: 'Ülalpeetavaid', phone: 'Telefon', email: 'E-post', years: 'aastat', none: 'Puudub', noPayments: 'Puuduvad' }
    : { propertyLoan: 'Property and loan', property: 'Property', price: 'Price', downPayment: 'Down payment', amount: 'Loan amount', term: 'Term', workIncome: 'Work and income', employment: 'Employment', income: 'Net income', otherIncome: 'Other income', obligations: 'Obligations', payments: 'Monthly loan payments', cardLimit: 'Credit card limit', personal: 'Personal', name: 'Name', birthDate: 'Date of birth', marital: 'Marital status', dependants: 'Dependants', phone: 'Phone', email: 'Email', years: 'years', none: 'None', noPayments: 'None' }
  const [banks, setBanks] = useState<Bank[]>([...BANKS])
  const [agree, setAgree] = useState(false)

  const sections: { title: string; rows: [string, string][] }[] = [
    { title: labels.propertyLoan, rows: [[labels.property, [app.kinnisvara_tyyp, app.asukoht].filter(Boolean).join(', ')], [labels.price, eur(app.kinnisvara_ostu_muugi_hind)], [labels.downPayment, eur(app.omafinantseering)], [labels.amount, eur(app.laenusumma)], [labels.term, `${app.laenu_tahtaeg_aastates} ${labels.years}`]] },
    { title: labels.workIncome, rows: [[labels.employment, app.toosuhe], [labels.income, eur(app.igakuine_netosissetulek)], [labels.otherIncome, app.muu_sissetulek ? eur(app.muu_sissetulek) : labels.none]] },
    { title: labels.obligations, rows: [[labels.payments, app.praegused_laenumaksed ? eur(app.praegused_laenumaksed) : labels.noPayments], [labels.cardLimit, app.krediitkaardi_limiidid ? eur(app.krediitkaardi_limiidid) : labels.none]] },
    { title: labels.personal, rows: [[labels.name, app.nimi], [labels.birthDate, app.synniaeg.split('-').reverse().join('.')], [labels.marital, app.perekonnaseis], [labels.dependants, String(app.ulalpeetavate_arv)], [labels.phone, app.telefon], [labels.email, app.email]] },
  ]

  return (
    <div className="mx-auto max-w-4xl px-4 py-8 pb-32 sm:px-8 lg:pb-12">
      <h1 className="fade-up font-display text-4xl">{copy.review}</h1>
      <p className="mt-2 text-lg text-muted">{copy.reviewText}</p>

      <div className="mt-8 grid gap-4 md:grid-cols-2">
        {sections.map((s) => (
          <Card key={s.title} className="fade-up p-6!">
            <div className="mb-4 flex items-center justify-between">
              <h2 className="font-semibold">{s.title}</h2>
              <button onClick={onEdit} className="flex items-center gap-1.5 rounded-full px-3 py-1 text-sm text-accent-deep hover:bg-accent-soft">
                <Pencil size={14} /> {copy.edit}
              </button>
            </div>
            <dl className="space-y-2 text-[0.95rem]">
              {s.rows.map(([k, v]) => (
                <div key={k} className="flex justify-between gap-4">
                  <dt className="text-muted">{k}</dt>
                  <dd className="text-right font-medium">{v || '—'}</dd>
                </div>
              ))}
            </dl>
          </Card>
        ))}
      </div>
      <p className="mt-4 text-sm text-muted">{locale === 'et' ? `Dokumendid: ${docs.map((d) => d.title).join(', ')} – kõik kontrollitud.` : `Documents: ${docs.map((d) => d.title).join(', ')} – all verified.`}</p>

      <Card className="mt-8 border-accent/40">
        <div className="flex items-center gap-3">
          <ShieldCheck className="text-accent" />
          <h2 className="text-xl font-semibold">{copy.giveConsent}</h2>
        </div>
        <div className="mt-5 grid gap-3 sm:grid-cols-3">
          {BANKS.map((b) => {
            const on = banks.includes(b)
            return (
              <label key={b} className={cx('flex cursor-pointer items-center gap-3 rounded-2xl border p-4 transition', on ? 'border-accent bg-accent-soft' : 'border-line')}>
                <input type="checkbox" className="size-5 accent-[#2f6b5e]" checked={on} onChange={() => setBanks(on ? banks.filter((x) => x !== b) : [...banks, b])} />
                <span className="grid size-9 place-items-center rounded-xl bg-ink font-bold text-white">{b.slice(-1)}</span>
                <span className="font-medium">{b}</span>
              </label>
            )
          })}
        </div>
        {banks.length === 0 && <p className="mt-3 text-sm text-warn">{copy.chooseBank}</p>}
        <label className="mt-6 flex items-start gap-3 text-[0.95rem]">
          <input type="checkbox" className="mt-1 size-5 accent-[#2f6b5e]" checked={agree} onChange={(e) => setAgree(e.target.checked)} />
          <span>{copy.agree}</span>
        </label>
        <Button className="mt-6 w-full sm:w-auto" disabled={!agree || !banks.length} onClick={() => onSend(banks)}>
          <Send size={18} /> {copy.sendToBanks}
        </Button>
      </Card>
    </div>
  )
}
