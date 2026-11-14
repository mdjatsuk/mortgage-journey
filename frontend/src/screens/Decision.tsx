import { useEffect, useRef, useState } from 'react'
import { CalendarClock, Check, Send } from 'lucide-react'
import type { Scored } from './Offers'
import { appCopy, type Locale } from '../i18n'
import { eur, pct } from '../lib/loan'
import { Button, Card, Typing, cx } from '../components/ui'

type Msg = { id: number; from: 'bank' | 'user' | 'system'; text: string; typing?: boolean }
type Phase = 'review' | 'consent' | 'confirmed'

// What the bank asks for before the contract – revealed one by one
const bankScript = (bank: string, locale: Locale) =>
  locale === 'et'
    ? [
        `Tere! Siin ${bank} kodulaenude meeskond. Aitäh, et valisid meid – sinu taotlus on nüüd minu laual.`,
        'Enne lepingu sõlmimist on vaja paari asja:\n1. Kinnisvara hindamisakt – telli see meie partnerhindajalt, kulu u 150–250 €.\n2. Kodukindlustus – peab kehtima alates notari päevast, kindlustusandja võid ise valida.\n3. Sissemakse tõend – väljavõte kontost, kus sissemakse summa on olemas.',
        'Kui need on olemas, saadan sulle lepingu projekti üle vaatamiseks ja broneerime notariaja. Küsi julgelt, kui midagi jääb ebaselgeks!',
      ]
    : [
        `Hello! This is the ${bank} mortgage team. Thank you for choosing us – your application is now on my desk.`,
        'Before signing the contract, a few things are needed:\n1. Property valuation report – arranged via our partner valuer, around €150–250.\n2. Home insurance – valid from the notary date, you may choose the insurer.\n3. Down payment proof – statement showing the deposit amount.',
        'Once these are ready, I will send you the contract draft for review and reserve a notary appointment. Please ask if anything is unclear!',
      ]

export function Decision({ offer, amount, years, locale, onConfirm }: { offer: Scored; amount: number; years: number; locale: Locale; onConfirm?: () => Promise<void> }) {
  const copy = appCopy[locale]
  const key = `kl.decision.${offer.bank}`
  const [phase, setPhase] = useState<Phase>(() => (localStorage.getItem(key) as Phase) || 'review')
  const [agree, setAgree] = useState(false)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [q, setQ] = useState('')
  const [confirming, setConfirming] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const id = useRef(0)
  const end = useRef<HTMLDivElement>(null)

  useEffect(() => {
    localStorage.setItem(key, phase)
  }, [key, phase])
  useEffect(() => {
    end.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
  }, [msgs])

  const bankSay = (text: string, wait: number, typeFor = 1400) => {
    const mid = ++id.current
    const timers = [
      setTimeout(() => setMsgs((m) => [...m, { id: mid, from: 'bank', text: '', typing: true }]), wait),
      setTimeout(() => setMsgs((m) => m.map((x) => (x.id === mid ? { ...x, text, typing: false } : x))), wait + typeFor),
    ]
    return timers
  }

  useEffect(() => {
    if (phase !== 'confirmed') return
    setMsgs([{ id: ++id.current, from: 'system', text: locale === 'et' ? `${offer.bank} võtab sinuga ühendust 3 tööpäeva jooksul.` : `${offer.bank} will contact you within 3 business days.` }])
    const timers = bankScript(offer.bank, locale).flatMap((t, i) => bankSay(t, 1200 + i * 3200))
    return () => timers.forEach(clearTimeout)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [phase, offer.bank, locale])

  const reply = (text: string) => {
    if (!text.trim()) return
    setMsgs((m) => [...m, { id: ++id.current, from: 'user', text: text.trim() }])
    setQ('')
    bankSay(locale === 'et' ? 'Aitäh! Panin selle kirja. Vaatan üle ja vastan sulle tööpäeva jooksul.' : 'Thank you! I noted that. I will review it and respond within a business day.', 400, 1200)
  }

  return (
    <div className="mx-auto max-w-3xl px-4 py-8 pb-32 sm:px-8 lg:pb-12">
      <Card className="fade-up">
        <div className="flex items-center gap-3">
          <span className="grid size-11 place-items-center rounded-xl bg-ink text-lg font-bold text-white">{offer.bank.slice(-1)}</span>
          <div>
            <p className="text-sm text-muted">{locale === 'et' ? 'Sinu valik' : 'Your choice'}</p>
            <h1 className="font-display text-3xl leading-tight">{offer.bank} {locale === 'et' ? 'pakkumine' : 'offer'}</h1>
          </div>
        </div>
        <div className="mt-6 grid grid-cols-2 gap-4 rounded-2xl bg-canvas p-4 sm:grid-cols-4">
          <Fig k={copy.payment} v={eur(offer.monthly)} />
          <Fig k={copy.rate} v={pct(offer.rate, 2)} />
          <Fig k={copy.apr} v={pct(offer.apr, 2)} />
          <Fig k={copy.loan} v={`${eur(amount)} · ${years} ${locale === 'et' ? 'a' : 'y'}`} />
        </div>

        {phase === 'review' && (
          <div className="fade-up mt-6 flex flex-wrap items-center justify-between gap-4">
            <p className="text-muted">{copy.good}</p>
            <Button onClick={() => setPhase('consent')}>{copy.continueDecision}</Button>
          </div>
        )}
        {phase === 'consent' && (
          <div className="fade-up mt-6 rounded-2xl border border-line p-5">
            <label className="flex cursor-pointer items-start gap-3">
              <input type="checkbox" checked={agree} onChange={(e) => setAgree(e.target.checked)} className="mt-1 size-5 shrink-0 accent-[#2f6b5e]" />
              <span>{locale === 'et' ? `Nõustun, et ${offer.bank} võtab minuga ühendust ja jätkab minu laenutaotluse menetlemist. Teised pangad saavad teate, et valisin teise pakkumise.` : `I agree that ${offer.bank} will contact me and continue processing my loan application. Other banks will be notified that I chose another offer.`}</span>
            </label>
            <div className="mt-5 flex justify-end gap-2">
              <Button variant="ghost" onClick={() => setPhase('review')}>{copy.backDecision}</Button>
              <Button
                disabled={!agree || confirming}
                onClick={() => {
                  setConfirming(true)
                  setError(null)
                  void (onConfirm?.() ?? Promise.resolve())
                    .then(() => setPhase('confirmed'))
                    .catch((reason) => setError(reason instanceof Error ? reason.message : 'Unable to submit the application.'))
                    .finally(() => setConfirming(false))
                }}
              >
                {confirming ? (locale === 'et' ? 'Saadan…' : 'Submitting…') : copy.confirm}
              </Button>
            </div>
            {error && <p className="mt-3 text-sm text-red-700">{error}</p>}
          </div>
        )}
      </Card>

      {phase === 'confirmed' && (
        <Card className="fade-up mt-6 p-0! overflow-hidden">
          <div className="flex items-center gap-3 border-b border-line px-5 py-4">
            <span className="relative grid size-10 place-items-center rounded-full bg-ink font-bold text-white">
              {offer.bank.slice(-1)}
              <span className="absolute -bottom-0.5 -right-0.5 size-3 rounded-full border-2 border-white bg-accent" />
            </span>
            <div>
              <p className="font-semibold">{offer.bank} · {locale === 'et' ? 'kodulaenud' : 'mortgage loans'}</p>
              <p className="text-sm text-muted">{copy.bankContact}</p>
            </div>
          </div>
          <div className="space-y-4 px-5 py-6" aria-live="polite">
            {msgs.map((m) =>
              m.from === 'system' ? (
                <div key={m.id} className="fade-up flex items-center gap-3 rounded-2xl bg-accent-soft px-4 py-3 text-accent-deep">
                  <span className="grid size-8 shrink-0 place-items-center rounded-full bg-accent text-white"><Check size={16} strokeWidth={3} /></span>
                  <span><b>{copy.accepted}</b> {m.text}</span>
                  <CalendarClock size={18} className="ml-auto hidden shrink-0 sm:block" />
                </div>
              ) : (
                <div key={m.id} className={cx('fade-up flex', m.from === 'user' && 'justify-end')}>
                  <div className={cx('max-w-[85%] whitespace-pre-line rounded-2xl px-4 py-3 leading-relaxed', m.from === 'user' ? 'rounded-br-md bg-ink text-white' : 'rounded-tl-md bg-canvas')}>
                    {m.typing ? <Typing /> : m.text}
                  </div>
                </div>
              ),
            )}
            <div ref={end} />
          </div>
          <form
            onSubmit={(e) => {
              e.preventDefault()
              reply(q)
            }}
            className="flex items-center gap-2 border-t border-line p-3"
          >
            <input value={q} onChange={(e) => setQ(e.target.value)} placeholder={locale === 'et' ? `Kirjuta ${offer.bank}-le…` : `Write to ${offer.bank}…`} className="min-w-0 flex-1 rounded-full bg-canvas px-4 py-3 outline-none focus:ring-4 focus:ring-accent/15" aria-label={copy.askLabel} />
            <button type="submit" disabled={!q.trim()} className="grid size-11 place-items-center rounded-full bg-accent text-white disabled:opacity-40" aria-label={copy.send}><Send size={18} /></button>
          </form>
        </Card>
      )}
    </div>
  )
}

const Fig = ({ k, v }: { k: string; v: string }) => (
  <div><p className="text-sm text-muted">{k}</p><p className="font-semibold tabular-nums">{v}</p></div>
)
