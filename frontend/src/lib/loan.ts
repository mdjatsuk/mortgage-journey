import { useEffect, useState } from 'react'

// Bank parameters (config, not user input)
export const PANGA_MARGINAAL = 1.7
export const DSTI = 0.4
export const MIN_SISSEMAKSE = 0.15

// Last known 6M Euribor, used only if the live fetch fails. Shown to the user as a fallback.
const EURIBOR_FALLBACK = { rate: 2.36, date: '2026-10-07' }

export type EuriborState = { rate: number; date: string; live: boolean; loading: boolean }

export function useEuribor(): EuriborState {
  const [state, setState] = useState<EuriborState>({ ...EURIBOR_FALLBACK, live: false, loading: true })
  useEffect(() => {
    let cancelled = false
    // ECB data API, 6-month Euribor monthly series
    fetch('https://data-api.ecb.europa.eu/service/data/FM/M.U2.EUR.RT.MM.EURIBOR6MD_.HSTA?lastNObservations=1&format=jsondata')
      .then((r) => (r.ok ? r.json() : Promise.reject()))
      .then((j) => {
        const series = Object.values(j.dataSets[0].series)[0] as { observations: Record<string, number[]> }
        const obs = Object.values(series.observations)[0][0]
        const period = j.structure.dimensions.observation[0].values.at(-1).id as string
        if (!cancelled && typeof obs === 'number') setState({ rate: obs, date: period, live: true, loading: false })
      })
      .catch(() => !cancelled && setState((s) => ({ ...s, loading: false })))
    return () => {
      cancelled = true
    }
  }, [])
  return state
}

export function annuity(principal: number, ratePct: number, years: number) {
  const r = ratePct / 100 / 12
  const n = years * 12
  if (principal <= 0 || n <= 0) return 0
  if (r === 0) return principal / n
  return (principal * r) / (1 - Math.pow(1 + r, -n))
}

export function maxLoan(freePayment: number, ratePct: number, years: number) {
  const r = ratePct / 100 / 12
  const n = years * 12
  if (freePayment <= 0) return 0
  return (freePayment * (1 - Math.pow(1 + r, -n))) / r
}

export type CalcInput = {
  kinnisvara_maksumus: number
  sissemakse_summa: number
  laenu_tahtaeg_aastates: number
  laenusaajate_arv: 1 | 2
  netosissetulek_kuus: number
  praegused_laenukohustused_kuus: number
  ulalpeetavate_arv: number
  kasutaja_intress?: number | null
}

export function calculate(i: CalcInput, euribor: number) {
  const efektiivne_intress = i.kasutaja_intress ?? euribor + PANGA_MARGINAAL
  const soovitud_laenusumma = Math.max(0, i.kinnisvara_maksumus - i.sissemakse_summa)
  // Each dependant lowers the usable share of income a little; two borrowers spread risk.
  const dsti = Math.max(0.25, DSTI - i.ulalpeetavate_arv * 0.02 + (i.laenusaajate_arv === 2 ? 0.02 : 0))
  const vaba_kuumakse = dsti * i.netosissetulek_kuus - i.praegused_laenukohustused_kuus
  const maksimaalne_laenusumma = maxLoan(vaba_kuumakse, efektiivne_intress, i.laenu_tahtaeg_aastates)
  const kuumakse = annuity(soovitud_laenusumma, efektiivne_intress, i.laenu_tahtaeg_aastates)
  const ltv = i.kinnisvara_maksumus ? (soovitud_laenusumma / i.kinnisvara_maksumus) * 100 : 0

  const warnings: string[] = []
  if (i.kinnisvara_maksumus < 15000 || i.kinnisvara_maksumus > 1000000)
    warnings.push('Vara hind peab jääma vahemikku 15 000 – 1 000 000 €.')
  if (i.sissemakse_summa < MIN_SISSEMAKSE * i.kinnisvara_maksumus)
    warnings.push(`Sissemakse peab olema vähemalt 15% ehk ${eur(MIN_SISSEMAKSE * i.kinnisvara_maksumus)}.`)
  if (soovitud_laenusumma > maksimaalne_laenusumma)
    warnings.push(`See summa tundub sinu sissetuleku kohta kõrge — praegu on realistlik kuni ~${eur(maksimaalne_laenusumma)}.`)

  return { efektiivne_intress, soovitud_laenusumma, maksimaalne_laenusumma, kuumakse, ltv, vaba_kuumakse, warnings }
}

export const eur = (n: number, digits = 0) =>
  new Intl.NumberFormat('et-EE', { style: 'currency', currency: 'EUR', maximumFractionDigits: digits, minimumFractionDigits: digits }).format(n || 0)

export const pct = (n: number, d = 1) => `${n.toLocaleString('et-EE', { maximumFractionDigits: d, minimumFractionDigits: d })}%`
