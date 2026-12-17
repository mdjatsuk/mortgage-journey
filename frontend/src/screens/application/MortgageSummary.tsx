import { ArrowRight, Landmark, ShieldCheck } from 'lucide-react'
import type { Application } from '../../data'
import type { Locale } from '../../i18n'
import { localizePropertyType } from '../../lib/propertyType'
import type { ApiOffer } from '../../lib/api'

type Props = { locale: Locale; app: Application; selectedBank: string; selectedOffer?: ApiOffer | null; onEdit: () => void }

export function MortgageSummary({ locale, app, selectedBank, selectedOffer, onEdit }: Props) {
  const en = locale === 'en'
  const euro = (amount: number) => amount.toLocaleString(en ? 'en-GB' : 'et-EE') + ' €'
  return (
        <aside className="min-w-0 lg:sticky lg:top-24" aria-label={en ? 'Your mortgage summary' : 'Sinu laenu kokkuvõte'}>
          <div className="overflow-hidden rounded-[1.6rem] border border-[#d5e5da] bg-white shadow-sm">
            <div className="bg-[#e8f2ed] px-5 py-5 sm:px-6">
              <div className="flex items-center gap-3">
                <span className="grid size-11 place-items-center rounded-2xl bg-white/80 text-accent-deep"><Landmark size={22}/></span>
                <div>
                  <p className="text-xs font-semibold uppercase tracking-wider text-accent-deep">
                    {en ? 'Your mortgage at a glance' : 'Sinu kodulaen'}
                  </p>
                  <h2 className="text-lg font-semibold">{selectedBank || (en ? 'Selected offer' : 'Valitud pank')}</h2>
                </div>
              </div>
              <p className="mt-6 text-xs font-medium text-muted">{en ? 'Loan amount' : 'Laenusumma'}</p>
              <p className="mt-1 text-3xl font-semibold tabular-nums text-[#163f32]">{euro(app.laenusumma)}</p>
              <p className="mt-1 text-xs text-muted">{en ? 'Simulated only, not an actual bank offer' : 'Ainult näitlik, mitte panga tegelik pakkumine'}</p>
              {selectedOffer && <div className="mt-4 border-t border-[#c5d9cb] pt-3 text-sm">
                <p className="text-xs text-muted">{en ? 'Current simulated payment' : 'Praegune näitlik kuumakse'}</p>
                <p className="mt-1 text-xl font-semibold">{euro(selectedOffer.monthlyPayment)}</p>
                <p className="mt-1 text-xs text-muted">{en ? 'Stress-test DSTI' : 'Stressitesti DSTI'}: {selectedOffer.affordability?.dstiPercentage?.toFixed(1) ?? '—'}%</p>
              </div>}
            </div>
            <dl className="grid grid-cols-2 gap-x-4 gap-y-5 px-5 py-6 text-sm sm:px-6">
              {[
                [en ? 'Property price' : 'Kodu hind', euro(app.kinnisvara_ostu_muugi_hind)],
                [en ? 'Down payment' : 'Sissemakse', euro(app.omafinantseering)],
                [en ? 'Term' : 'Periood', app.laenu_tahtaeg_aastates + (en ? ' years' : ' aastat')],
                [en ? 'Property type' : 'Vara tüüp', localizePropertyType(app.kinnisvara_tyyp, locale) || '—'],
                [en ? 'Location' : 'Asukoht', app.asukoht || '—'],
                [en ? 'Net income' : 'Netosissetulek', euro(app.igakuine_netosissetulek)],
                [en ? 'Existing loans' : 'Laenumaksed', euro(app.praegused_laenumaksed)],
              ].map(([label, value]) => <div key={label}>
                <dt className="text-xs text-muted">{label}</dt>
                <dd className="mt-1 font-semibold tabular-nums">{value}</dd>
              </div>)}
            </dl>
            <div className="border-t border-line px-5 py-4 sm:px-6">
              <button type="button" onClick={onEdit} className="inline-flex items-center gap-1.5 text-sm font-semibold text-accent-deep underline underline-offset-4">
                {en ? 'Change scenario or bank' : 'Muuda stsenaariumi või panka'}
                <ArrowRight size={14}/>
              </button>
            </div>
          </div>
          <div className="mt-4 flex gap-2 rounded-2xl bg-white/70 p-4 text-xs leading-relaxed text-muted">
            <ShieldCheck size={18} className="shrink-0 text-accent-deep"/>
            <p>{en ? 'You review the information before any submission. The assistant cannot submit on your behalf.'
              : 'Enne esitamist kontrollid andmed ise. Assistent ei saa taotlust sinu eest esitada.'}</p>
          </div>
        </aside>
  )
}
