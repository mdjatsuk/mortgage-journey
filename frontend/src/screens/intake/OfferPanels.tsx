import { useMemo, useState } from 'react'
import { Award, Check, Send, Sparkles } from 'lucide-react'
import { BANKS, type Bank } from '../../data'
import { Button, cx } from '../../components/ui'
import { eur, pct } from '../../lib/loan'
import { appCopy, type Locale } from '../../i18n'
import { offerPassesChecks, translateAffordabilityReasons, type ApiOffer, type Recommendation, type Simulation, type GuestSimulation } from '../../lib/api'

export function SendCard({ locale, onSend, onReview }: { locale: Locale; onSend: (b: Bank[]) => void; onReview: () => void }) {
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

export function OffersCard({ list, rec, locale, onChoose }: { list: ApiOffer[]; rec: Recommendation; final?: boolean; locale: Locale; onChoose?: (b: Bank) => void }) {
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
                <button type="button" onClick={() => setOpen(open === o.bankName ? null : o.bankName)} className="inline-flex items-center justify-center gap-1.5 rounded-full border border-line bg-white px-3 py-1.5 text-sm font-semibold text-accent-deep transition hover:border-accent" aria-expanded={open === o.bankName}>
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

export function GuestSimCard({ baseline, simulated, alternatives, inputs, suggestedDownPayment, locale, onApply }: GuestSimulation & {
  locale: Locale
  onApply: (inputs: import('../../lib/api').GuestScenarioInputs) => void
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

export function SimCard({ result, base, locale }: { result: Simulation; base: number; locale: Locale }) {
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

