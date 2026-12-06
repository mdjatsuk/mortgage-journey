import { useMemo, useState } from 'react'
import { ArrowRight, Check, ChevronDown, Landmark, TrendingDown, TrendingUp } from 'lucide-react'
import { Button, cx } from '../../components/ui'
import { eur, pct } from '../../lib/loan'
import { offerPassesChecks, translateAffordabilityReasons, type ApiOffer, type GuestScenarioInputs, type GuestSimulation } from '../../lib/api'
import type { Locale } from '../../i18n'
import { ExplainButton } from './ExplainButton'

type Scenario = {
  key: string
  title: string
  offers: ApiOffer[]
  termYears: number
  current: boolean
  apply?: GuestScenarioInputs
}

const approximateInterest = (offer: ApiOffer) => Math.max(0, offer.totalRepayment - offer.loanAmount)
const comparable = (left: ApiOffer[], right: ApiOffer[]) =>
  left.length === right.length && left.every((offer) => {
    const other = right.find((item) => item.bankName === offer.bankName)
    return Boolean(other &&
      other.loanTermYears === offer.loanTermYears &&
      Math.abs(other.monthlyPayment - offer.monthlyPayment) < 0.01 &&
      Math.abs(other.totalRepayment - offer.totalRepayment) < 0.01 &&
      other.loanAmount === offer.loanAmount &&
      other.isEligible === offer.isEligible &&
      other.affordability?.isWithinThresholds === offer.affordability?.isWithinThresholds &&
      other.affordability?.dstiPercentage === offer.affordability?.dstiPercentage)
  })
const sign = (value: number) => value > 0 ? '+' : value < 0 ? '−' : ''
const signedEuro = (value: number) => sign(value) + eur(Math.abs(value))
const ratio = (value: number, max: number) =>
  Math.max(2, Math.min(100, max > 0 ? value / max * 100 : 0))

function MeasureBar({ label, value, max, text, alternate, locale, onExplain }: {
  label: string; value: number; max: number; text: string; alternate?: boolean
  locale: Locale; onExplain?: (topic: string, context: string) => void
}) {
  return (
    <div className="mt-3">
      <div className="flex items-center justify-between gap-2 text-xs">
        <span className="inline-flex items-center gap-1 text-muted">{label}
          {onExplain && <ExplainButton locale={locale} topic={label}
            context={`Explain the comparison value ${label}: ${text}.`} onExplain={onExplain} compact />}
        </span>
        <strong className="tabular-nums">{text}</strong>
      </div>
      <div className="mt-1 h-2 overflow-hidden rounded-full bg-[#e4e8e5]" role="img"
        aria-label={label + ': ' + text}>
        <div className={cx('h-full rounded-full', alternate ? 'bg-[#95784a]' : 'bg-accent')}
          style={{ width: ratio(value, max) + '%' }} />
      </div>
    </div>
  )
}

export function WhatIfComparison({ baseline, simulated, alternatives = [], inputs, suggestedDownPayment, locale, onApply, onExplain }: GuestSimulation & {
  locale: Locale
  onApply: (inputs: GuestScenarioInputs) => void
  onExplain?: (topic: string, context: string) => void
}) {
  const en = locale === 'en'
  const variants = useMemo<Scenario[]>(() => {
    if (!baseline.length) return []
    const term = baseline[0].loanTermYears
    const current: Scenario = {
      key: 'current', title: en ? 'Your current scenario' : 'Sinu praegune stsenaarium',
      termYears: term, offers: baseline, current: true,
    }
    const list = [current]
    const changed = simulated.length && !comparable(baseline, simulated)
    if (changed) {
      list.push({
        key: 'adjusted', title: en ? 'Adjusted scenario' : 'Muudetud stsenaarium',
        termYears: simulated[0].loanTermYears, offers: simulated,
        current: false, apply: inputs,
      })
    }
    for (const option of alternatives) {
      if (comparable(option.offers, baseline) || list.some((v) => comparable(v.offers, option.offers)))
        continue
      list.push({
        key: 'term-' + option.loanPeriodYears,
        title: en ? option.loanPeriodYears + '-year loan' : option.loanPeriodYears + '-aastane laen',
        offers: option.offers, termYears: option.loanPeriodYears, current: false,
        apply: { ...inputs, loanPeriodYears: option.loanPeriodYears },
      })
    }
    return list
  }, [baseline, simulated, alternatives, inputs, en])

  const banks = baseline.map((offer) => offer.bankName)
  const preferred = baseline.filter(offerPassesChecks)
    .sort((a, b) => a.monthlyPayment - b.monthlyPayment)[0]?.bankName ?? banks[0] ?? ''
  const [selectedBank, setSelectedBank] = useState(preferred)
  const [selectedOption, setSelectedOption] = useState('')
  const [showBankTable, setShowBankTable] = useState(false)
  const bank = banks.includes(selectedBank) ? selectedBank : preferred
  const original = variants[0]
  const options = variants.filter((variant) => !variant.current)
  const alternate = options.find((option) => option.key === selectedOption) ?? options[0]
  const currentOffer = original?.offers.find((offer) => offer.bankName === bank)
  const changedOffer = alternate?.offers.find((offer) => offer.bankName === bank)
  if (!original || !currentOffer) return null

  const currentInterest = approximateInterest(currentOffer)
  const changedInterest = changedOffer ? approximateInterest(changedOffer) : 0
  const changePerMonth = changedOffer ? changedOffer.monthlyPayment - currentOffer.monthlyPayment : 0
  const interestSaving = changedOffer ? currentInterest - changedInterest : 0
  const yearsDifference = changedOffer ? currentOffer.loanTermYears - changedOffer.loanTermYears : 0
  const samePrincipal = Boolean(changedOffer && currentOffer.loanAmount === changedOffer.loanAmount)
  const maxMonthly = Math.max(currentOffer.monthlyPayment, changedOffer?.monthlyPayment ?? 0)
  const maxInterest = Math.max(currentInterest, changedInterest)
  const affordable = changedOffer ? offerPassesChecks(changedOffer) : false
  const stress = changedOffer?.affordability
  const stressHeadroom = stress?.dstiPercentage == null ? null :
    stress.dstiLimitPercentage - stress.dstiPercentage
  const baselineTermLabel = en ? currentOffer.loanTermYears + ' years' : currentOffer.loanTermYears + ' aastat'
  const newTermLabel = en ? (changedOffer?.loanTermYears ?? 0) + ' years' : (changedOffer?.loanTermYears ?? 0) + ' aastat'
  const explain = (topic: string, context: string) => onExplain?.(topic, context)

  const explanation = !changedOffer
    ? en ? 'Choose a scenario to see its effects.' : 'Vali võrdlemiseks stsenaarium.'
    : changePerMonth > 0 && interestSaving > 0
      ? en
        ? `Pay ${eur(changePerMonth)} more each month, but about ${eur(interestSaving)} less in interest over the modeled loan term.`
        : `Kuumakse kasvab ${eur(changePerMonth)}, kuid arvutuslik intressikulu väheneb umbes ${eur(interestSaving)}.`
      : changePerMonth < 0 && interestSaving < 0
        ? en
          ? `Pay ${eur(Math.abs(changePerMonth))} less each month, but about ${eur(Math.abs(interestSaving))} more in interest over time.`
          : `Kuumakse väheneb ${eur(Math.abs(changePerMonth))}, kuid intressikulu suureneb umbes ${eur(Math.abs(interestSaving))}.`
        : en
          ? `The monthly payment changes by ${signedEuro(changePerMonth)} and projected interest by ${signedEuro(-interestSaving)}.`
          : `Kuumakse muutus on ${signedEuro(changePerMonth)} ja arvutusliku intressikulu muutus ${signedEuro(-interestSaving)}.`

  const card = (offer: ApiOffer, title: string, current: boolean) => {
    const interest = approximateInterest(offer)
    const assessment = offer.affordability
    const pass = offerPassesChecks(offer)
    return (
      <section className={cx('min-w-0 rounded-2xl border p-4', current
        ? 'border-line bg-white' : 'border-accent/50 bg-accent-soft/40')}
        aria-label={title}>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h4 className="font-semibold">{title}</h4>
          <span className={cx('rounded-full px-2 py-0.5 text-xs font-medium',
            current ? 'bg-canvas text-muted' : pass ? 'bg-accent-soft text-accent-deep' : 'bg-red-50 text-red-700')}>
            {current ? (en ? 'Current' : 'Praegune')
              : pass ? (en ? 'Indicative checks passed' : 'Eelkontroll läbitud')
                : (en ? 'Does not meet checks' : 'Ei vasta tingimustele')}
          </span>
        </div>
        <p className="mt-3 flex items-center gap-1 text-xs font-medium text-muted">{en ? 'Monthly payment' : 'Igakuine makse'}
          {onExplain && <ExplainButton locale={locale} topic={en ? 'monthly payment' : 'kuumakse'}
            context={`Explain this ${current ? 'current' : 'alternative'} scenario payment ${eur(offer.monthlyPayment)} per month for ${offer.bankName}.`}
            onExplain={explain} compact />}
        </p>
        <p className="text-2xl font-bold tabular-nums tracking-tight">{eur(offer.monthlyPayment)}<span className="text-sm font-normal text-muted">{en ? '/mo' : '/kuu'}</span></p>
        <MeasureBar label={en ? 'Monthly budget commitment' : 'Igakuine kohustus'} value={offer.monthlyPayment}
          max={maxMonthly} text={eur(offer.monthlyPayment)} alternate={!current} locale={locale} onExplain={onExplain}/>
        <MeasureBar label={en ? 'Estimated total interest' : 'Hinnanguline intressikulu'}
          value={interest} max={maxInterest} text={eur(interest)} alternate={!current} locale={locale} onExplain={onExplain}/>
        <dl className="mt-4 grid grid-cols-2 gap-x-4 gap-y-3 border-t border-line pt-3 text-xs">
          <div><dt className="flex items-center gap-1 text-muted">{en ? 'Term' : 'Periood'}
            {onExplain && <ExplainButton locale={locale} topic={en ? 'loan term' : 'laenuperiood'} context={`Explain the ${offer.loanTermYears}-year loan term and its payment/interest trade-off.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{offer.loanTermYears} {en ? 'years' : 'aastat'}</dd></div>
          <div><dt className="flex items-center gap-1 text-muted">{en ? 'Interest rate assumed' : 'Arvestuslik intress'}
            {onExplain && <ExplainButton locale={locale} topic={en ? 'interest rate' : 'intressimäär'} context={`Explain the modeled ${pct(offer.interestRate, 2)} interest rate for this ${offer.bankName} simulated offer.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{pct(offer.interestRate, 2)}</dd></div>
          <div><dt className="flex items-center gap-1 text-muted">{en ? 'Total bank repayment' : 'Kokku pangale'}
            {onExplain && <ExplainButton locale={locale} topic={en ? 'total repayment' : 'kogutagasimakse'} context={`Explain modeled total repayment of ${eur(offer.totalRepayment)} for this scenario.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{eur(offer.totalRepayment)}</dd></div>
          <div><dt className="flex items-center gap-1 text-muted">{en ? 'Loan principal' : 'Laenusumma'}
            {onExplain && <ExplainButton locale={locale} topic={en ? 'loan principal' : 'laenusumma'} context={`Explain the loan principal of ${eur(offer.loanAmount)} in relation to the down payment.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{eur(offer.loanAmount)}</dd></div>
          <div><dt className="flex items-center gap-1 text-muted">{en ? 'Stress-test DSTI' : 'Stressitesti DSTI'}
            {onExplain && <ExplainButton locale={locale} topic="DSTI" context={`Explain stress-test DSTI ${assessment?.dstiPercentage?.toFixed(1) ?? 'unavailable'}% and the ${assessment?.dstiLimitPercentage ?? 50}% threshold.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{assessment?.dstiPercentage?.toFixed(1) ?? '—'}% / {assessment?.dstiLimitPercentage ?? 50}%</dd></div>
          <div><dt className="flex items-center gap-1 text-muted">LTV
            {onExplain && <ExplainButton locale={locale} topic="LTV" context={`Explain estimated LTV ${assessment?.estimatedLtvPercentage?.toFixed(1) ?? 'unavailable'}% for this scenario.`} onExplain={explain} compact />}</dt>
            <dd className="mt-1 font-semibold">{assessment?.estimatedLtvPercentage?.toFixed(1) ?? '—'}%</dd></div>
        </dl>
        {!pass && <ul className="mt-3 list-disc space-y-1 pl-4 text-xs text-red-700">
          {translateAffordabilityReasons(offer, locale).map((reason) => <li key={reason}>{reason}</li>)}
        </ul>}
      </section>
    )
  }

  return (
    <div className="min-w-0 space-y-4 rounded-2xl border border-accent/30 bg-white p-3 text-sm sm:p-5">
      <header>
        <p className="text-xs font-semibold uppercase tracking-wider text-accent-deep">{en ? 'Mortgage what-if analysis' : 'Kodulaenu mis-siis-kui analüüs'}</p>
        <h3 className="mt-1 text-lg font-semibold">{options.length
          ? (en ? 'Compare your choices side by side' : 'Võrdle võimalusi kõrvuti')
          : (en ? 'No financial change calculated' : 'Arvutuses ei muutunud ükski näitaja')}</h3>
        <p className="mt-1 text-xs text-muted">{en
          ? 'Based on the same simulated bank calculations. Your original mortgage details remain unchanged until you explicitly apply a different option.'
          : 'Võrdlus kasutab samu näidispankade arvutusi. Esialgsed laenuandmed ei muutu enne, kui kinnitad uue valiku.'}</p>
      </header>

      {banks.length > 1 && <div>
        <p className="mb-2 text-xs font-semibold">{en ? 'Choose a bank model to compare' : 'Vali võrdlemiseks näidispank'}</p>
        <div className="flex flex-wrap gap-2" role="group" aria-label={en ? 'Simulated bank selection' : 'Näidispanga valik'}>
          {banks.map((name) => <button key={name} type="button" onClick={() => setSelectedBank(name)}
            aria-pressed={bank === name}
            className={cx('min-h-10 rounded-full border px-3 py-2 text-xs font-semibold transition',
              bank === name ? 'border-accent bg-accent text-white' : 'border-line bg-white text-accent-deep hover:border-accent')}>
            {bank === name && <Check className="mr-1 inline" size={13}/>} {name}
          </button>)}
        </div>
      </div>}

      {!!alternate && changedOffer ? <>
        {options.length > 1 && <div>
          <p className="mb-2 text-xs font-semibold">{en ? 'Compare against your current choice' : 'Võrdle praeguse valikuga'}</p>
          <div className="flex flex-wrap gap-2" role="group" aria-label={en ? 'Alternative scenarios' : 'Alternatiivsed stsenaariumid'}>
            {options.map((item) => <button key={item.key} type="button" onClick={() => setSelectedOption(item.key)}
              aria-pressed={item.key === alternate.key}
              className={cx('min-h-10 rounded-full border px-3 py-2 text-xs font-semibold',
                item.key === alternate.key ? 'border-accent bg-accent-soft text-accent-deep' : 'border-line bg-white text-muted')}>
              {item.termYears !== original.termYears ? (en ? item.termYears + ' years' : item.termYears + ' aastat') : item.title}
            </button>)}
          </div>
        </div>}

        <div className="rounded-xl border border-accent/25 bg-accent-soft/50 p-4" role="status">
          <p className="text-xs font-semibold uppercase tracking-wide text-accent-deep">{en ? 'What changes?' : 'Mis muutub?'}</p>
          <p className="mt-1 text-base font-semibold leading-relaxed">{explanation}</p>
          {yearsDifference > 0 && <p className="mt-2 text-xs font-medium text-accent-deep">
            {en
              ? `You would finish paying the mortgage ${yearsDifference} years sooner.`
              : `Saaksid laenu makstud ${yearsDifference} aastat varem.`}
          </p>}
          {stressHeadroom != null && stressHeadroom >= 0 && stressHeadroom <= 10 && <p className="mt-2 text-xs text-[#74471c]">
            {en
              ? `Budget caution: the modeled stress DSTI is ${stress!.dstiPercentage!.toFixed(1)}%, only ${stressHeadroom.toFixed(1)} percentage points below the ${stress!.dstiLimitPercentage}% threshold. Consider whether the higher payment leaves enough room for other expenses.`
              : `Eelarve hoiatus: stressitesti DSTI on ${stress!.dstiPercentage!.toFixed(1)}% ehk vaid ${stressHeadroom.toFixed(1)} protsendipunkti alla ${stress!.dstiLimitPercentage}% piiri. Mõtle, kas suurem kuumakse jätab piisavalt raha muudeks kuludeks.`}
          </p>}
          <div className="mt-3 grid grid-cols-2 gap-3 sm:grid-cols-3">
            <div><p className="text-xs text-muted">{en ? 'Monthly payment change' : 'Kuumakse erinevus'}</p><p className="font-semibold tabular-nums">{signedEuro(changePerMonth)}</p></div>
            <div><p className="text-xs text-muted">{en ? 'Interest cost change' : 'Intressikulu erinevus'}</p><p className="font-semibold tabular-nums">{signedEuro(-interestSaving)}</p></div>
            <div><p className="text-xs text-muted">{en ? 'Loan term difference' : 'Laenuperioodi erinevus'}</p><p className="font-semibold">{yearsDifference > 0 ? '−' : yearsDifference < 0 ? '+' : ''}{Math.abs(yearsDifference)} {en ? 'years' : 'aastat'}</p></div>
          </div>
        </div>

        <div className="grid gap-3 sm:grid-cols-2">
          {card(currentOffer, en ? 'Current · ' + baselineTermLabel : 'Praegune · ' + baselineTermLabel, true)}
          {card(changedOffer, en ? 'Alternative · ' + newTermLabel : 'Alternatiiv · ' + newTermLabel, false)}
        </div>

        {!samePrincipal && <p className="rounded-xl border border-line bg-canvas p-3 text-xs text-muted">
          {en
            ? 'The loan principal also changes, so compare the up-front down payment as well as the monthly and interest figures.'
            : 'Muutub ka laenusumma. Võrdle lisaks kuumaksele ja intressile ka omafinantseeringut.'}
          {inputs?.downPayment != null ? ' ' + (en ? 'Alternative down payment: ' : 'Alternatiivne sissemakse: ') + eur(inputs.downPayment) + '.' : ''}
          {onExplain && <span className="ml-2 inline-flex"><ExplainButton locale={locale} topic={en ? 'down payment' : 'sissemakse'}
            context={`Explain the alternative down payment ${inputs?.downPayment == null ? 'for this scenario' : eur(inputs.downPayment)} and how it changes the loan principal.`}
            onExplain={explain} compact /></span>}
        </p>}

        {!affordable && <p className="rounded-xl border border-red-300 bg-red-50 p-3 text-xs text-red-800">
          {en ? 'This alternative does not pass the simulated affordability or bank conditions. It should not be selected without changing the inputs.' :
            'Alternatiiv ei läbi näitlikku maksevõime või pangatingimuste kontrolli. Muuda enne valimist sisendandmeid.'}
        </p>}

        <div className="flex flex-wrap items-center gap-3">
          <Button disabled={!affordable || !alternate.apply} onClick={() => alternate.apply && onApply(alternate.apply)}>
            {en ? 'Use this alternative' : 'Kasuta seda alternatiivi'} <ArrowRight size={16}/>
          </Button>
          <span className="text-xs text-muted">{en
            ? 'Requires confirmation; your current scenario is not changed by comparison.'
            : 'Vajab kinnitamist; võrdlus ei muuda praegust stsenaariumi.'}</span>
        </div>

        {banks.length > 1 && <details open={showBankTable} onToggle={(event) => setShowBankTable(event.currentTarget.open)}
          className="rounded-xl border border-line p-3">
          <summary className="flex cursor-pointer items-center gap-2 font-semibold text-accent-deep">
            <Landmark size={17} />{en ? 'Compare the same change across all simulated banks' : 'Vaata sama muudatust kõigis näidispankades'}
            <ChevronDown size={15} className="ml-auto" />
          </summary>
          <div className="mt-3 overflow-x-auto">
            <table className="w-full min-w-[460px] border-collapse text-left text-xs">
              <thead><tr className="border-b border-line text-muted">
                <th scope="col" className="p-2">{en ? 'Bank model' : 'Näidispank'}</th>
                <th scope="col" className="p-2">{en ? 'Current / month' : 'Praegu / kuu'}</th>
                <th scope="col" className="p-2">{en ? 'Alternative / month' : 'Alternatiiv / kuu'}</th>
                <th scope="col" className="p-2">{en ? 'Interest change' : 'Intressikulu muutus'}</th>
              </tr></thead>
              <tbody>{banks.map((name) => {
                const base = original.offers.find((offer) => offer.bankName === name)
                const alt = alternate.offers.find((offer) => offer.bankName === name)
                if (!base || !alt) return null
                return <tr key={name} className="border-b border-line/60">
                  <th scope="row" className="p-2 font-semibold">{name}</th>
                  <td className="p-2 tabular-nums">{eur(base.monthlyPayment)}</td>
                  <td className="p-2 tabular-nums">{eur(alt.monthlyPayment)}{!offerPassesChecks(alt) && ' ⚠'}</td>
                  <td className="p-2 tabular-nums">{signedEuro(approximateInterest(alt) - approximateInterest(base))}</td>
                </tr>
              })}</tbody>
            </table>
          </div>
        </details>}
      </> : <p className="rounded-xl bg-canvas p-3 text-sm">
        {en ? 'The requested inputs produce the same estimated figures as your current scenario. Try a different term, down payment or amount.' :
          'Sisendandmed ei muuda praegusi arvutusi. Võrdle teist perioodi, sissemakset või summat.'}
      </p>}

      {suggestedDownPayment != null && <p className="rounded-xl bg-canvas p-3 text-sm">
        <TrendingDown size={16} className="mr-2 inline text-accent-deep"/>
        {en ? 'Estimated down payment for the target payment: ' : 'Sihtkuumakse saavutamiseks vajalik hinnanguline sissemakse: '}
        <strong>{eur(suggestedDownPayment)}</strong>
      </p>}
      <p className="flex items-start gap-2 text-xs text-muted">
        <TrendingUp size={15} className="mt-0.5 shrink-0"/>
        {en
          ? 'Illustrative fixed-assumption calculation: interest rates, Euribor and lender decisions may change. Total repayment excludes your initial down payment; estimated interest = total repayment minus loan principal. DSTI is a stressed affordability ratio, not your ordinary payment-to-income percentage.'
          : 'Näitlik arvutus samadel eeldustel: intressid, Euribor ja pankade otsused võivad muutuda. Pangale tagasi makstav summa ei sisalda omafinantseeringut; intressikulu on kogutagasimakse miinus laenusumma. DSTI on stressitesti näitaja, mitte tavalise kuumakse suhe sissetulekusse.'}
      </p>
    </div>
  )
}
