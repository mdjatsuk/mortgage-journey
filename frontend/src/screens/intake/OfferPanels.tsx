import { useMemo, useState } from 'react'
import { AmortizationTimeline } from './AmortizationTimeline'
import { Award, Check, Send, Sparkles } from 'lucide-react'
import { BANKS, type Bank } from '../../data'
import { Button, cx } from '../../components/ui'
import { eur, pct } from '../../lib/loan'
import { appCopy, type Locale } from '../../i18n'
import { offerPassesChecks, translateAffordabilityReasons, type ApiOffer, type Recommendation, type Simulation } from '../../lib/api'
import { ExplainButton } from './ExplainButton'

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

type ExplainTopic = 'Euribor' | 'margin' | 'APR' | 'monthly payment' | 'interest rate' | 'total repayment' | 'loan principal' | 'DSTI' | 'LTV' | 'down payment' | 'loan term' | 'annuity vs equal principal' | 'recommendation score'
export function OffersCard({ list, rec, locale, onChoose, onExplain, onExplainGeneral, onCompareTerms, onPriority, priority }: {
  list: ApiOffer[]; rec: Recommendation; final?: boolean; locale: Locale
  onChoose?: (b: Bank) => void
  onExplain?: (offer: ApiOffer, topic: ExplainTopic, context: string) => void
  onExplainGeneral?: (topic: ExplainTopic, context: string) => void
  onCompareTerms?: (offer: ApiOffer) => void
  onPriority?: (priority: 'monthly' | 'interest') => void
  priority?: 'monthly' | 'interest'
}) {
  const sorted = useMemo(() => [...list].sort((a, b) => (a.bankName === rec.bankName ? -1 : b.bankName === rec.bankName ? 1 : a.monthlyPayment - b.monthlyPayment)), [list, rec])
  const [open, setOpen] = useState<string | null>(null)
  const openOffer = sorted.find((o) => o.bankName === open)
  const ex = openOffer && explainOffer(openOffer, list, openOffer.bankName === rec.bankName, locale)
  return (
    <div className="space-y-3 font-sans">
      <p className="text-xs font-medium text-muted">{locale === 'et' ? 'Ainult simulatsioon: Luminori, SEB ja Swedbanki nimed tähistavad näidismudeleid, mitte nende pankade päris pakkumisi.' : 'Simulation only: Luminor, SEB and Swedbank are labels for demonstration models, not real offers from those banks.'}</p>
      {onPriority && (
        <div className="rounded-xl border border-accent/25 bg-accent-soft/40 p-3">
          <p className="text-sm font-semibold">{locale === 'en' ? 'What matters most to you?' : 'Mis on sinu jaoks kõige olulisem?'}</p>
          <p className="mt-1 text-xs text-muted">{locale === 'en'
            ? 'Tell the assistant your goal to discuss trade-offs. This will not change loan calculations.'
            : 'Vali oma eelistus, et arutada kompromisse. Laenuarvutused ei muutu.'}</p>
          <div className="mt-2 flex flex-wrap gap-2">
            <button type="button" onClick={() => onPriority('monthly')}
              aria-pressed={priority === 'monthly'}
              className={cx('rounded-full border px-3 py-2 text-xs font-medium', priority === 'monthly' ? 'border-accent bg-accent text-white' : 'border-line bg-white text-accent-deep')}>
              {locale === 'en' ? 'Lower monthly payment' : 'Väiksem kuumakse'}
            </button>
            <button type="button" onClick={() => onPriority('interest')}
              aria-pressed={priority === 'interest'}
              className={cx('rounded-full border px-3 py-2 text-xs font-medium', priority === 'interest' ? 'border-accent bg-accent text-white' : 'border-line bg-white text-accent-deep')}>
              {locale === 'en' ? 'Less lifetime interest' : 'Väiksem intressikulu'}
            </button>
          </div>
        </div>
      )}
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
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-xs font-semibold text-white">
                      <Award size={12} /> {locale === 'en' ? 'Recommended' : 'Soovitatud'}
                    </span>
                    <span className="text-xs font-semibold tabular-nums text-accent-deep">
                      {locale === 'en' ? 'Score' : 'Tulemus'} {rec.score.toFixed(2)}
                    </span>
                    {onExplainGeneral && <ExplainButton locale={locale} topic="recommendation score"
                      context={`Explain why the ${rec.bankName} simulated offer has recommendation score ${rec.score.toFixed(2)}. Its modeled interest rate is ${pct(o.interestRate, 2)}, monthly payment is ${eur(o.monthlyPayment)}, and total repayment is ${eur(o.totalRepayment)}. The deterministic score weights interest rate 40%, monthly payment 30%, and total repayment 30%, relative to eligible simulated offers. Explain that this is a comparison aid, not a lender decision.`}
                      onExplain={(topic, context) => onExplainGeneral(topic as ExplainTopic, context)} compact />}
                  </div>
                )}
              </div>
              {!offerPassesChecks(o) && <p className="mt-1 text-xs font-semibold text-bad">{locale === 'et' ? 'Ei vasta eelhindamise tingimustele' : 'Does not meet preliminary checks'}</p>}
               <div className="mt-1 flex items-center gap-2">
                 <p className="text-2xl font-semibold tabular-nums">{eur(o.monthlyPayment)}</p>
                 {onExplain && <ExplainButton locale={locale} topic="monthly payment"
                   context="Explain the modeled monthly payment for this exact simulated offer. Include what it consists of and the assumptions that affect it."
                   onExplain={(topic, context) => onExplain(o, topic as ExplainTopic, context)} compact />}
               </div>
              <p className="text-sm text-muted">{locale === 'en' ? 'per month' : 'kuus'}</p>
              <dl className="mt-3 space-y-1 border-t border-line pt-3 text-sm">
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">{locale === 'en' ? 'Interest' : 'Intress'}</dt>
                  <dd className="flex items-center gap-2 font-semibold tabular-nums">{pct(o.interestRate, 2)}
                    {onExplain && <ExplainButton locale={locale} topic="interest rate"
                      context="Explain this offer's modeled interest rate and how the reference rate and bank margin relate to it."
                      onExplain={(topic, context) => onExplain(o, topic as ExplainTopic, context)} compact />}
                  </dd>
                </div>
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">{locale === 'en' ? 'Total' : 'Kokku'}</dt>
                  <dd className="flex items-center gap-2 font-semibold tabular-nums">{eur(o.totalRepayment)}
                    {onExplain && <ExplainButton locale={locale} topic="total repayment"
                      context="Explain the total repayment for this exact simulated offer and distinguish it from the initial down payment."
                      onExplain={(topic, context) => onExplain(o, topic as ExplainTopic, context)} compact />}
                  </dd>
                </div>
              </dl>
              {onExplain && (
                <div className="mt-2 flex flex-wrap gap-2" aria-label={locale === 'en' ? 'Explain interest terms' : 'Intressi selgitused'}>
                  {(['Euribor', 'margin', 'APR', 'down payment', 'loan term', 'annuity vs equal principal'] as ExplainTopic[]).map((topic) =>
                    <ExplainButton key={topic} locale={locale} topic={topic}
                      context={`Explain ${topic} in relation to this simulated offer. Keep the explanation specific to the user's mortgage scenario, but do not claim that a simulated offer is binding or approved.`}
                      onExplain={(item, context) => onExplain(o, item as ExplainTopic, context)} />)}
                </div>
              )}
              {o.affordability?.dstiPercentage != null && (
                <div className="mt-3 border-t border-line pt-2 text-xs text-muted">
                  <span className="inline-flex items-center gap-1">DSTI: {o.affordability.dstiPercentage.toFixed(1)}% / {o.affordability.dstiLimitPercentage}%
                    {onExplain && <ExplainButton locale={locale} topic="DSTI"
                      context="Explain this offer's stress-test DSTI value and threshold, including what it measures and what it does not mean."
                      onExplain={(topic, context) => onExplain(o, topic as ExplainTopic, context)} compact />}
                  </span>
                  <span className="mx-2">·</span>
                  <span className="inline-flex items-center gap-1">LTV: {o.affordability.estimatedLtvPercentage?.toFixed(1) ?? '—'}%
                    {onExplain && <ExplainButton locale={locale} topic="LTV"
                      context="Explain this offer's estimated loan-to-value (LTV) figure and what it means for the borrower's own contribution."
                      onExplain={(topic, context) => onExplain(o, topic as ExplainTopic, context)} compact />}
                  </span>
                </div>
              )}
              <div className="mt-auto flex flex-col gap-2 pt-4">
                <button type="button" onClick={() => setOpen(open === o.bankName ? null : o.bankName)} className="inline-flex items-center justify-center gap-1.5 rounded-full border border-line bg-white px-3 py-1.5 text-sm font-semibold text-accent-deep transition hover:border-accent" aria-expanded={open === o.bankName}>
                  <Sparkles size={14} /> {open === o.bankName ? appCopy[locale].hideExplanation : appCopy[locale].why}
                </button>
                {onCompareTerms && (
                  <button type="button" onClick={() => onCompareTerms(o)}
                    className="inline-flex min-h-9 items-center justify-center rounded-full border border-accent/30 bg-white px-3 text-sm font-medium text-accent-deep hover:border-accent">
                    {locale === 'en' ? 'Compare 20 vs 30 years' : 'Võrdle 20 ja 30 aastat'}
                  </button>
                )}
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
          {(() => {
            const principal = openOffer.loanAmount
            const totalInterest = openOffer.totalInterestCost ??
              Math.max(0, openOffer.totalRepayment - principal)
            const full = principal + totalInterest
            return (
              <div className="mt-4 rounded-xl bg-canvas p-3">
                <p className="font-semibold">{locale === 'en' ? 'What will you pay over the loan term?' : 'Kui palju maksad kogu laenuperioodil?'}</p>
                <div className="mt-2 flex h-3 overflow-hidden rounded-full bg-line" role="img"
                  aria-label={locale === 'en'
                    ? `Principal ${eur(principal)}; modeled interest ${eur(totalInterest)}`
                    : `Laenusumma ${eur(principal)}; arvutuslik intressikulu ${eur(totalInterest)}`}>
                  <div className="bg-accent" style={{ width: `${full > 0 ? principal / full * 100 : 0}%` }} />
                  <div className="bg-[#95784a]" style={{ width: `${full > 0 ? totalInterest / full * 100 : 0}%` }} />
                </div>
                <div className="mt-2 flex flex-wrap justify-between gap-2 text-xs">
                  <span>{locale === 'en' ? 'Loan principal' : 'Laenusumma'}: <strong>{eur(principal)}</strong></span>
                  <span>{locale === 'en' ? 'Modeled interest' : 'Arvutuslik intressikulu'}: <strong>{eur(totalInterest)}</strong></span>
                </div>
                <p className="mt-2 text-xs text-muted">{locale === 'en'
                  ? 'Simulated total under an unchanged reference rate. Excludes fees and future Euribor changes.'
                  : 'Näitlik kogukulu muutumatu baasintressi korral. Tasud ja Euribori tulevased muutused ei sisaldu.'}</p>
                {openOffer.referenceRate != null && openOffer.interestMargin != null && (
                  <p className="mt-2 text-xs">
                    {locale === 'en' ? 'Model reference rate' : 'Mudeli baasintress'}: <strong>{pct(openOffer.referenceRate, 2)}</strong>
                    {' + '}{locale === 'en' ? 'bank margin' : 'panga marginaal'}: <strong>{pct(openOffer.interestMargin, 2)}</strong>
                    {' = '}{pct(openOffer.interestRate, 2)}
                  </p>
                )}
                {onExplain && <ExplainButton locale={locale} topic="total mortgage cost"
                  context="Explain this offer's principal, modeled total interest, and total repayment, including which costs are excluded."
                  onExplain={(topic, context) => onExplain(openOffer, topic as ExplainTopic, context)} />}
              </div>
            )
          })()}
          <AmortizationTimeline offerId={openOffer.id} locale={locale} />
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

// The visual comparison lives in its own self-contained interactive component.
export { WhatIfComparison as GuestSimCard } from './WhatIfComparison'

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

