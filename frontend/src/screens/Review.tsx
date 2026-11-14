import { useState } from 'react'
import { Pencil, Send, ShieldCheck } from 'lucide-react'
import { BANKS, type Application, type Bank, type Doc } from '../data'
import { Button, Card, cx } from '../components/ui'
import { appCopy, type Locale } from '../i18n'
import { eur } from '../lib/loan'

export function Review({ app, docs, onEdit, onSend, locale }: { app: Application; docs: Doc[]; onEdit: () => void; onSend: (banks: Bank[]) => void; locale: Locale }) {
  const copy = appCopy[locale]
  const [banks, setBanks] = useState<Bank[]>([...BANKS])
  const [agree, setAgree] = useState(false)

  const sections: { title: string; rows: [string, string][] }[] = [
    { title: locale === 'et' ? 'Vara ja laen' : 'Property and loan', rows: [[locale === 'et' ? 'Vara' : 'Property', [app.kinnisvara_tyyp, app.asukoht].filter(Boolean).join(', ')], [locale === 'et' ? 'Hind' : 'Price', eur(app.kinnisvara_ostu_muugi_hind)], [locale === 'et' ? 'Sissemakse' : 'Down payment', eur(app.omafinantseering)], [locale === 'et' ? 'Laenusumma' : 'Loan amount', eur(app.laenusumma)], [locale === 'et' ? 'Periood' : 'Term', `${app.laenu_tahtaeg_aastates} ${locale === 'et' ? 'aastat' : 'years'}`]] },
    { title: locale === 'et' ? 'Töö ja sissetulek' : 'Employment and income', rows: [[locale === 'et' ? 'Töösuhe' : 'Employment', app.toosuhe], [locale === 'et' ? 'Netosissetulek' : 'Net income', eur(app.igakuine_netosissetulek)], [locale === 'et' ? 'Muu sissetulek' : 'Other income', app.muu_sissetulek ? eur(app.muu_sissetulek) : (locale === 'et' ? 'Puudub' : 'None')]] },
    { title: locale === 'et' ? 'Kohustused' : 'Commitments', rows: [[locale === 'et' ? 'Laenumaksed kuus' : 'Monthly loan payments', app.praegused_laenumaksed ? eur(app.praegused_laenumaksed) : (locale === 'et' ? 'Puuduvad' : 'None')], [locale === 'et' ? 'Krediitkaardi limiit' : 'Credit card limit', app.krediitkaardi_limiidid ? eur(app.krediitkaardi_limiidid) : (locale === 'et' ? 'Puudub' : 'None')]] },
    { title: locale === 'et' ? 'Isiklik' : 'Personal', rows: [[locale === 'et' ? 'Nimi' : 'Name', app.nimi], [locale === 'et' ? 'Sünniaeg' : 'Birth date', app.synniaeg.split('-').reverse().join('.')], [locale === 'et' ? 'Perekonnaseis' : 'Marital status', app.perekonnaseis], [locale === 'et' ? 'Ülalpeetavaid' : 'Dependants', String(app.ulalpeetavate_arv)], [locale === 'et' ? 'Telefon' : 'Phone', app.telefon], [locale === 'et' ? 'E-post' : 'Email', app.email]] },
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
