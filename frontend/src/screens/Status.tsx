import { AlertCircle, ArrowRight, Check, Clock, Loader2, LogOut, RotateCcw, X } from 'lucide-react'
import { AGENTS, type Bank } from '../data'
import { appCopy, type Locale } from '../i18n'
import type { BankEvent, BankStatus } from '../lib/events'
import { AgentAvatar, Button, Card, Chip, cx } from '../components/ui'

const PIPE: { key: BankStatus; label: string }[] = [
  { key: 'sent', label: 'Saadetud' },
  { key: 'processing', label: 'Töötlemisel' },
  { key: 'offer', label: 'Pakkumine' },
]

export function Status({ banks, statuses, events, onRetry, onViewOffers, onLeave, locale }: { banks: Bank[]; statuses: Record<string, BankStatus>; events: BankEvent[]; onRetry: () => void; onViewOffers: () => void; onLeave: () => void; locale: Locale }) {
  const copy = appCopy[locale]
  const answered = banks.filter((b) => ['offer', 'declined'].includes(statuses[b])).length
  const offers = banks.filter((b) => statuses[b] === 'offer').length
  const allDone = banks.every((b) => ['offer', 'declined', 'timeout'].includes(statuses[b]))

  return (
    <div className="mx-auto max-w-4xl px-4 py-8 pb-32 sm:px-8 lg:pb-12">
      <div className="fade-up flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="font-display text-4xl">{copy.status}</h1>
          <p className="mt-2 text-lg text-muted">{copy.statusText}</p>
        </div>
        <Chip tone={allDone ? 'accent' : 'warn'}>
          {!allDone && <Loader2 size={14} className="animate-spin" />}
          {answered}/{banks.length} {locale === 'et' ? 'panka vastanud' : 'banks responded'}
        </Chip>
      </div>

      <div className="mt-8 grid gap-4 md:grid-cols-3">
        {banks.map((b) => (
          <BankCard key={b} bank={b} status={statuses[b] ?? 'sent'} onRetry={onRetry} locale={locale} />
        ))}
      </div>

      <div className="mt-6 flex flex-col gap-3 rounded-3xl bg-accent-soft p-5 text-accent-deep sm:flex-row sm:items-center">
        <LogOut className="shrink-0" />
        <p className="flex-1">{locale === 'et' ? 'Sa ei pea siin ootama. Saadame e-kirja ja SMS-i, kui kõik pakkumised on kohal – tule tagasi millal tahad.' : 'You do not need to wait here. We will send an email and SMS when all offers are in – come back anytime.'}</p>
        <Button variant="ghost" className="text-accent-deep!" onClick={onLeave}>{copy.leave}</Button>
      </div>

      <Card className="mt-8">
        <h2 className="text-lg font-semibold">{copy.whatIsHappening}</h2>
        {events.length === 0 ? (
          <div className="mt-5 space-y-3">
            <div className="skeleton h-12 rounded-2xl" />
            <div className="skeleton h-12 w-3/4 rounded-2xl" />
            <p className="text-muted">{copy.waitingForResponse}</p>
          </div>
        ) : (
          <ol className="relative mt-5 space-y-5 before:absolute before:bottom-2 before:left-[17px] before:top-2 before:w-px before:bg-line">
            {[...events].reverse().map((e, i) => (
              <li key={e.at + e.text} className={cx('relative flex gap-3', i === 0 && 'fade-up')}>
                <AgentAvatar id={e.agent} />
                <div>
                  <p className="text-sm text-muted">
                    {copy.agentNames[e.agent]} · {new Date(e.at).toLocaleTimeString(locale === 'et' ? 'et-EE' : 'en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' })}
                  </p>
                  <p className={cx(e.status === 'timeout' && 'text-bad')}>{e.text}</p>
                </div>
              </li>
            ))}
          </ol>
        )}
      </Card>

      <div className="mt-8 flex flex-wrap items-center justify-end gap-3">
        {!allDone && offers > 0 && <span className="text-muted">{locale === 'et' ? 'Osa panku alles mõtleb.' : 'Some banks are still thinking.'}</span>}
        <Button disabled={offers === 0} onClick={onViewOffers} variant={allDone ? 'primary' : 'soft'}>
          {allDone ? copy.compareOffers : locale === 'et' ? `Vaata ${offers} saabunud pakkumist` : `View ${offers} received offer${offers === 1 ? '' : 's'}`} <ArrowRight size={18} />
        </Button>
      </div>
    </div>
  )
}

function BankCard({ bank, status, onRetry, locale }: { bank: Bank; status: BankStatus; onRetry: () => void; locale: Locale }) {
  const idx = status === 'offer' || status === 'declined' ? 2 : status === 'processing' || status === 'timeout' ? 1 : 0
  return (
    <Card className={cx('fade-up p-5!', status === 'timeout' && 'border-bad/40', status === 'offer' && 'border-accent/50')}>
      <div className="flex items-center gap-3">
        <span className="grid size-10 place-items-center rounded-xl bg-ink font-bold text-white">{bank.slice(-1)}</span>
        <span className="text-lg font-semibold">{bank}</span>
      </div>
      <ol className="mt-5 space-y-3">
        {PIPE.map((p, i) => {
          const isLast = i === 2
          const label = isLast && status === 'declined' ? 'Keeldutud' : isLast ? 'Pakkumine saabunud' : p.label
          const done = i < idx || (i === idx && (status === 'offer' || status === 'declined'))
          const active = i === idx && !done
          return (
            <li key={p.key} className={cx('flex items-center gap-3', i > idx && 'text-[#a8a293]')}>
              <span className={cx('grid size-6 place-items-center rounded-full', done ? (isLast && status === 'declined' ? 'bg-bad text-white' : 'bg-accent text-white') : active ? (status === 'timeout' ? 'bg-bad-soft text-bad' : 'bg-warn-soft text-warn') : 'border border-line')}>
                {done ? isLast && status === 'declined' ? <X size={13} /> : <Check size={13} /> : active ? status === 'timeout' ? <AlertCircle size={13} /> : <Loader2 size={13} className="animate-spin" /> : null}
              </span>
              {label}
            </li>
          )
        })}
      </ol>
      {status === 'timeout' && (
        <div className="mt-4 rounded-2xl bg-bad-soft p-3 text-sm text-bad">
          <p className="flex items-center gap-1.5 font-medium"><Clock size={14} /> {locale === 'et' ? 'Pank ei vastanud õigel ajal' : 'The bank did not respond in time'}</p>
          <button onClick={onRetry} className="mt-2 flex items-center gap-1.5 font-semibold underline underline-offset-4">
            <RotateCcw size={14} /> Proovi uuesti
          </button>
        </div>
      )}
    </Card>
  )
}
