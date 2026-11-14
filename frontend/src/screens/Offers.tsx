import { useMemo, useState } from 'react'
import { Award, Check, Info, Loader2, XCircle } from 'lucide-react'
import { OFFERS, type Bank, type Offer } from '../data'
import type { BankStatus } from '../lib/events'
import { annuity, eur, pct } from '../lib/loan'
import { Button, Card, Chip, Term, cx } from '../components/ui'
import type { Locale } from '../i18n'

export type Scored = Offer & { rate: number; monthly: number }

// Ranked by KKM – the all-in yearly cost incl. fees – lowest first
export function scoreOffers(banks: Bank[], statuses: Record<string, BankStatus>, euribor: number, amount: number, years: number): Scored[] {
  return banks
    .filter((b) => statuses[b] === 'offer')
    .map((b) => {
      const o = OFFERS[b] as Offer
      const rate = euribor + o.margin + (o.fixed ? 0.35 : 0)
      // spread one-off fees over the loan term so they show up in the monthly cost
      return { ...o, rate, monthly: annuity(amount, rate, years) + o.fees / (years * 12) }
    })
    .sort((a, b) => a.apr - b.apr)
}

export function Offers({ locale, banks, statuses, euribor, amount, years, onChoose, onAsk, loading }: { locale: Locale; banks: Bank[]; statuses: Record<string, BankStatus>; euribor: number; amount: number; years: number; onChoose: (o: Scored) => void; onAsk: (q: string) => void; loading?: boolean }) {
  const en = locale === 'en'
  const ranked = useMemo(() => scoreOffers(banks, statuses, euribor, amount, years), [banks, statuses, euribor, amount, years])
  const [pickedBank, setPickedBank] = useState<Bank | null>(null)
  const best = ranked[0]
  const pending = banks.filter((b) => !['offer', 'declined'].includes(statuses[b]))
  const declined = banks.filter((b) => statuses[b] === 'declined')

  if (loading)
    return (
      <div className="mx-auto max-w-6xl px-4 py-8 sm:px-8">
        <div className="skeleton h-10 w-72 rounded-xl" />
        <div className="mt-8 grid gap-4 md:grid-cols-3">{[0, 1, 2].map((i) => <div key={i} className="skeleton h-96 rounded-3xl" />)}</div>
        <p className="mt-6 flex items-center gap-2 text-muted"><Loader2 size={18} className="animate-spin" /> {en ? 'The analysis assistant is comparing offers…' : 'Analüüsi assistent võrdleb pakkumisi…'}</p>
      </div>
    )

  if (!best)
    return (
      <div className="mx-auto max-w-xl px-4 py-16 text-center">
        <span className="mx-auto grid size-14 place-items-center rounded-2xl bg-canvas text-muted"><Info /></span>
        <h1 className="mt-5 font-display text-3xl">{en ? 'No offers yet' : 'Pakkumisi veel pole'}</h1>
        <p className="mt-2 text-muted">{en ? 'You will see an offer as soon as the first bank responds. You can leave in the meantime.' : 'Niipea kui esimene pank vastab, näed pakkumist siin. Võid vahepeal rahulikult lahkuda.'}</p>
      </div>
    )

  return (
    <div className="mx-auto max-w-6xl px-4 py-8 pb-32 sm:px-8 lg:pb-12">
      <h1 className="fade-up font-display text-4xl">{en ? 'Your offers' : 'Sinu pakkumised'}</h1>
      <p className="mt-2 text-lg text-muted">
        {eur(amount)} · {years} {en ? 'years' : 'aastat'}. {en ? 'Sorted by total cost (APR).' : 'Järjestatud kogukulu (KKM) järgi.'} {pending.length > 0 && `${pending.join(', ')} ${en ? 'still pending.' : 'veel ootel.'}`}
      </p>

      <div className="-mx-4 mt-10 flex snap-x snap-mandatory gap-4 overflow-x-auto px-4 pb-2 pt-4 md:mx-0 md:grid md:grid-cols-3 md:overflow-visible md:px-0">
        {ranked.map((o) => {
          const top = o.bank === best.bank
          return (
            <Card key={o.bank} className={cx('relative w-[85%] shrink-0 snap-center p-6! md:w-auto', top && 'border-2 border-accent shadow-[0_20px_50px_-25px_rgba(47,107,94,0.5)]')}>
              {top && (
                <span className="absolute -top-3.5 left-6 flex items-center gap-1.5 rounded-full bg-accent px-3 py-1 text-sm font-semibold text-white"><Award size={15} /> {en ? 'Recommended' : 'Soovitatud'}</span>
              )}
              <div className="flex items-center gap-3">
                <span className="grid size-10 place-items-center rounded-xl bg-ink font-bold text-white">{o.bank.slice(-1)}</span>
                <span className="text-lg font-semibold">{o.bank}</span>
              </div>
              {top && ranked.length > 1 && <p className="mt-3 text-sm font-medium text-accent-deep">{en ? 'Lowest total cost' : 'Madalaim kogukulu'}</p>}
              <p className="mt-5 text-muted">{en ? 'Monthly payment' : 'Kuumakse'}</p>
              <p className="font-display text-4xl tabular-nums">{eur(o.monthly)}</p>
              <dl className="mt-5 space-y-2.5 border-t border-line pt-4 text-[0.95rem]">
                <Row k={en ? 'Interest' : 'Intress'} v={pct(o.rate, 2)} />
                <Row k={<Term onAsk={onAsk}>{en ? 'Margin' : 'Marginaal'}</Term>} v={pct(o.margin, 2)} />
                <Row k={en ? 'Type' : 'Tüüp'} v={o.fixed ? (en ? 'Fixed 5 years' : 'Fikseeritud 5 a') : (en ? 'Floating (Euribor)' : 'Ujuv (Euribor)')} />
                <Row k={<Term onAsk={onAsk}>{en ? 'APR' : 'KKM'}</Term>} v={pct(o.apr, 2)} />
                <Row k={en ? 'Fees' : 'Tasud'} v={eur(o.fees)} />
                <Row k={en ? 'Term' : 'Periood'} v={`${years} ${en ? 'y' : 'a'}`} />
              </dl>
              <ul className="mt-4 space-y-1.5 text-sm text-muted">
                {o.conditions.map((c) => <li key={c} className="flex gap-2"><Check size={15} className="mt-0.5 shrink-0 text-accent" />{c}</li>)}
              </ul>
              <Button variant={top ? 'primary' : 'soft'} className="mt-6 w-full" onClick={() => (setPickedBank(o.bank), onChoose(o))}>
                {pickedBank === o.bank ? (en ? 'Selected' : 'Valitud') : (en ? 'Choose this offer' : 'Vali see pakkumine')}
              </Button>
            </Card>
          )
        })}
        {declined.map((b) => (
          <Card key={b} className="w-[85%] shrink-0 snap-center border-dashed bg-transparent p-6! md:w-auto">
            <div className="flex items-center gap-3 opacity-60">
              <span className="grid size-10 place-items-center rounded-xl bg-[#b5afa2] font-bold text-white">{b.slice(-1)}</span>
              <span className="text-lg font-semibold">{b}</span>
            </div>
            <div className="mt-4"><Chip tone="bad"><XCircle size={14} /> {en ? 'Declined' : 'Keeldus'}</Chip></div>
            <p className="mt-4 text-muted">{en ? 'The bank did not make an offer because the requested amount exceeds its limit for your current employment history.' : 'Pank ei teinud pakkumist: soovitud summa ületab nende piiri sinu praeguse staaži juures.'}</p>
            <p className="mt-3 text-sm text-muted">{en ? 'This does not affect other banks’ decisions or your credit history.' : 'See ei mõjuta teiste pankade otsuseid ega sinu krediidiajalugu.'}</p>
          </Card>
        ))}
        {pending.map((b) => (
          <Card key={b} className="w-[85%] shrink-0 snap-center border-dashed bg-transparent p-6! md:w-auto">
            <div className="flex items-center gap-3 text-muted"><Loader2 className="animate-spin" size={18} /> {b} {en ? 'pending' : 'ootel'}</div>
            <div className="skeleton mt-5 h-10 rounded-xl" />
            <div className="skeleton mt-3 h-24 rounded-xl" />
          </Card>
        ))}
      </div>
    </div>
  )
}

const Row = ({ k, v }: { k: React.ReactNode; v: string }) => (
  <div className="flex justify-between gap-2"><dt className="text-muted">{k}</dt><dd className="font-semibold tabular-nums">{v}</dd></div>
)
