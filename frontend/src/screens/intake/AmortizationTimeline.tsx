import { useEffect, useState } from 'react'
import type { Locale } from '../../i18n'
import { eur } from '../../lib/loan'

type YearPoint = {
  year: number
  remainingPrincipal: number
  cumulativeInterest: number
  cumulativePrincipal: number
}
type Amortization = {
  offerId: string
  assumedAnnualInterestRatePercent: number
  initialPrincipal: number
  estimatedTotalInterest: number
  years: YearPoint[]
  disclaimer: string
}

const API = (import.meta.env.VITE_API_URL as string | undefined ?? 'http://localhost:5044').replace(/\/$/, '')

export function AmortizationTimeline({ offerId, locale }: { offerId?: string; locale: Locale }) {
  const [data, setData] = useState<Amortization | null>(null)
  const [error, setError] = useState(false)
  useEffect(() => {
    const scenarioId = localStorage.getItem('kl.scenarioId')
    if (!offerId || !scenarioId) {
      setData(null)
      return
    }
    const abort = new AbortController()
    setData(null)
    setError(false)
    fetch(`${API}/api/scenarios/${encodeURIComponent(scenarioId)}/offers/${encodeURIComponent(offerId)}/amortization`, {
      signal: abort.signal,
    }).then(async response => {
      if (!response.ok) throw new Error('SCHEDULE_UNAVAILABLE')
      return await response.json() as Amortization
    }).then(schedule => {
      if (schedule.offerId.toLowerCase() !== offerId.toLowerCase()) throw new Error('OFFER_MISMATCH')
      setData(schedule)
    }).catch(() => {
      if (!abort.signal.aborted) setError(true)
    })
    return () => abort.abort()
  }, [offerId])

  if (!offerId || !localStorage.getItem('kl.scenarioId')) return null
  if (error) return <p className="mt-2 text-xs text-muted">{locale === 'en'
    ? 'The amortization schedule is unavailable. Please regenerate your current offers.'
    : 'Tagasimaksegraafik pole saadaval. Arvuta kehtivad pakkumised uuesti.'}</p>
  if (!data?.years.length) return <p className="mt-2 text-xs text-muted">{locale === 'en'
    ? 'Loading repayment timeline…' : 'Laenugraafik laadib…'}</p>

  const points = data.years
  const maxYear = Math.max(1, points[points.length - 1].year)
  const maxValue = Math.max(1, data.initialPrincipal, ...points.map(point => point.cumulativeInterest))
  const x = (year: number) => 24 + 552 * year / maxYear
  const y = (value: number) => 174 - 148 * value / maxValue
  const remainingLine = points.map(p => `${x(p.year).toFixed(1)},${y(p.remainingPrincipal).toFixed(1)}`).join(' ')
  const interestLine = points.map(p => `${x(p.year).toFixed(1)},${y(p.cumulativeInterest).toFixed(1)}`).join(' ')
  const ticks = points.filter(p => p.year === 0 || p.year === maxYear || p.year % 5 === 0)

  return (
    <div className="mt-4 rounded-xl border border-line bg-white p-3">
      <p className="text-sm font-semibold">{locale === 'en' ? 'How your mortgage changes over time' : 'Kuidas laen aja jooksul muutub'}</p>
      <div className="mt-2 flex flex-wrap gap-3 text-xs">
        <span className="inline-flex items-center gap-1.5"><span className="inline-block size-2.5 rounded-sm bg-accent" />
          {locale === 'en' ? 'Remaining principal' : 'Laenujääk'}</span>
        <span className="inline-flex items-center gap-1.5"><span className="inline-block size-2.5 rounded-sm bg-[#95784a]" />
          {locale === 'en' ? 'Interest paid so far' : 'Makstud intress'}</span>
      </div>
      <svg viewBox="0 0 600 205" className="mt-2 w-full" role="img"
        aria-label={locale === 'en'
          ? 'Illustrative year-by-year remaining loan balance and cumulative interest'
          : 'Näitlik laenujäägi ja makstud intressi graafik aastate lõikes'}>
        <line x1="24" x2="576" y1="174" y2="174" stroke="currentColor" opacity="0.25" />
        <line x1="24" x2="576" y1="100" y2="100" stroke="currentColor" opacity="0.1" />
        <polyline points={remainingLine} fill="none" stroke="#2f6b5e" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" />
        <polyline points={interestLine} fill="none" stroke="#95784a" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" />
        {ticks.map(p => <text key={p.year} x={x(p.year)} y="195" fontSize="12" fill="currentColor" textAnchor="middle">{p.year}</text>)}
      </svg>
      <div className="mt-2 flex flex-wrap justify-between gap-2 text-xs">
        <span>{locale === 'en' ? 'Initial principal' : 'Algne laenusumma'}: <strong>{eur(data.initialPrincipal)}</strong></span>
        <span>{locale === 'en' ? 'Modeled lifetime interest' : 'Arvutuslik koguintress'}: <strong>{eur(data.estimatedTotalInterest)}</strong></span>
      </div>
      <p className="mt-2 text-xs text-muted">{locale === 'en'
        ? 'Illustrative schedule assuming the modeled interest rate stays constant. Not an Euribor forecast; fees excluded.'
        : 'Näitlik graafik eeldab muutumatut mudeli intressimäära. See ei ole Euribori prognoos; tasud ei sisaldu.'}</p>
    </div>
  )
}
