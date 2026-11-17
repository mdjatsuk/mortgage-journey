import { useEffect, useRef, useState } from 'react'
import { ChevronUp, PanelRightClose, PanelRightOpen, Send, X } from 'lucide-react'
import type { AgentId } from '../data'
import { appCopy, type Locale } from '../i18n'
import { AgentAvatar, Typing, cx } from './ui'

export const STEPS = ['Sinu plaan', 'Pakkumised', 'Taotlus']
const STEP_LABELS = {
  et: STEPS,
  en: ['Your plan', 'Offers', 'Application'],
} as const

export function TopBar({ step, name, progress, locale, onToggleLanguage, onHome }: { step: number; name?: string; progress?: number; locale: Locale; onToggleLanguage: () => void; onHome: () => void }) {
  const copy = appCopy[locale]
  return (
    <header className="sticky top-0 z-30 h-16 overflow-anchor-none bg-white/85 backdrop-blur-md">
      <div className="mx-auto flex h-16 max-w-[1400px] items-center gap-3 px-4 sm:gap-8 sm:px-8">
        <button type="button" onClick={onHome} className="flex shrink-0 items-center gap-2 text-left" aria-label={copy.appTitle}>
          <svg width="26" height="26" viewBox="0 0 26 26" aria-hidden>
            <path d="M3 12.5 13 4l10 8.5V22a1 1 0 0 1-1 1h-6v-6h-6v6H4a1 1 0 0 1-1-1z" fill="none" stroke="var(--color-accent)" strokeWidth="2.2" strokeLinejoin="round" />
          </svg>
          <span className="hidden font-display text-[1.2rem] tracking-tight sm:inline">{copy.appTitle}</span>
        </button>
        <span title={locale === 'et' ? 'Näidiskeskkond: pankade pakkumised ja Smart-ID on simuleeritud' : 'Demonstration: bank offers and Smart-ID are simulated'}
          className="shrink-0 rounded-full border border-amber-300 bg-amber-50 px-2 py-1 text-[10px] font-semibold tracking-wide text-amber-900">
          {locale === 'et' ? 'DEMO' : 'DEMO'}
        </span>

        {step >= 0 && progress !== undefined && (
          <div className="mx-auto flex max-w-xl flex-1 items-center gap-3" role="progressbar" aria-valuenow={progress} aria-valuemin={0} aria-valuemax={100} aria-label={locale === 'et' ? 'Kodulaenu teekonna etapid' : 'Mortgage journey stages'}>
            <span className="shrink-0 text-xs text-muted sm:text-sm">{progress === 100
              ? copy.complete : (locale === 'et' ? `Samm ${step + 1}/3` : `Step ${step + 1}/3`)}</span>
            <div className="relative flex-1">
              <span className="absolute inset-x-0 top-1/2 h-2 -translate-y-1/2 overflow-hidden rounded-full bg-line">
                <span className="block h-full rounded-full bg-accent transition-[width] duration-700 ease-out" style={{ width: `${progress}%` }} />
              </span>
              <div className="relative flex justify-between">
                {STEP_LABELS[locale].map((label, index) => {
                  const completed = index < step
                  const active = index === step
                  return (
                    <span
                      key={label}
                      title={label}
                      aria-label={label}
                      className={cx(
                        'grid size-5 place-items-center rounded-full border-2 bg-white transition-colors duration-500',
                        completed || active ? 'border-accent' : 'border-line',
                      )}
                    >
                      <span className={cx('size-2 rounded-full transition-colors duration-500', completed ? 'bg-accent' : active ? 'bg-accent/70' : 'bg-line')} />
                    </span>
                  )
                })}
              </div>
            </div>
            <span className="hidden w-24 shrink-0 text-right text-xs font-semibold text-accent-deep sm:inline">{STEP_LABELS[locale][step] ?? STEP_LABELS[locale][0]}</span>
          </div>
        )}

        <div className="ml-auto flex shrink-0 items-center gap-2.5 text-sm">
          <button type="button" onClick={onToggleLanguage} className="grid h-9 w-11 place-items-center rounded-full border border-line bg-white text-xs font-semibold uppercase tracking-wide text-muted transition hover:border-accent hover:text-accent-deep">
            {locale === 'et' ? 'EN' : 'ET'}
          </button>
          {name ? (
            <>
              <span className="hidden text-right leading-tight md:block">
                <span className="block font-medium">{name}</span>
              </span>
              <span className="grid size-9 place-items-center rounded-full bg-accent-soft font-semibold text-accent-deep">
                {name.split(' ').map((p) => p[0]).join('')}
              </span>
            </>
          ) : null}
        </div>
      </div>
      <div className="h-px bg-gradient-to-r from-transparent via-line to-transparent" />
    </header>
  )
}

export type ChatMsg = { id: number; from: 'agent' | 'user'; agent?: AgentId; text: string; typing?: boolean }

const SUGGESTED = ['Mis on marginaal?', 'Mis on Euribor?', 'Mis on KKM?', 'Kui palju ma laenata saan?']

export function AgentPanel({ agent, messages, onAsk, locale }: { agent: AgentId; messages: ChatMsg[]; onAsk: (q: string) => void; locale: Locale }) {
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const copy = appCopy[locale]
  const [hidden, setHiddenState] = useState(() => localStorage.getItem('kl.panelHidden') === '1')
  const [seen, setSeen] = useState(messages.length)
  const setHidden = (h: boolean) => {
    setHiddenState(h)
    localStorage.setItem('kl.panelHidden', h ? '1' : '0')
    setSeen(messages.length)
  }
  const unread = hidden ? messages.filter((m) => m.from === 'agent' && !m.typing).length - messages.slice(0, seen).filter((m) => m.from === 'agent' && !m.typing).length : 0
  const listRef = useRef<HTMLDivElement>(null)
  const dialogRef = useRef<HTMLDivElement>(null)
  const openButtonRef = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    if (!open) return
    const dialog = dialogRef.current
    const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null
    const previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    const focusable = () => [...(dialog?.querySelectorAll<HTMLElement>(
      'button:not([disabled]), input:not([disabled]), textarea:not([disabled]), a[href], [tabindex]:not([tabindex="-1"])'
    ) ?? [])].filter((item) => item.getClientRects().length > 0)
    focusable()[0]?.focus()
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        setOpen(false)
      } else if (event.key === 'Tab') {
        const items = focusable()
        if (!items.length) { event.preventDefault(); return }
        const first = items[0], last = items[items.length - 1]
        if (event.shiftKey && document.activeElement === first) {
          event.preventDefault(); last.focus()
        } else if (!event.shiftKey && document.activeElement === last) {
          event.preventDefault(); first.focus()
        }
      }
    }
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.body.style.overflow = previousOverflow
      window.requestAnimationFrame(() => {
        if (openButtonRef.current) openButtonRef.current.focus()
        else previous?.focus()
      })
    }
  }, [open])
  useEffect(() => {
    listRef.current?.scrollTo({ top: listRef.current.scrollHeight, behavior: 'smooth' })
  }, [messages])
  const last = [...messages].reverse().find((m) => m.from === 'agent' && !m.typing)

  const submit = (text: string) => {
    if (!text.trim()) return
    onAsk(text.trim())
    setQ('')
  }

  const body = (
    <>
      <div className="flex items-center gap-3 border-b border-line px-5 py-4">
        <div className="relative">
          <AgentAvatar id={agent} size={44} />
          <span className="absolute -bottom-0.5 -right-0.5 size-3.5 rounded-full border-2 border-white bg-accent" />
        </div>
        <div className="min-w-0">
          <p className="text-xs uppercase tracking-wider text-muted">{copy.current}</p>
          <p className="font-semibold">{copy.agentNames[agent]}</p>
        </div>
        <button onClick={() => setOpen(false)} className="ml-auto rounded-full p-2 text-muted hover:bg-black/5 lg:hidden" aria-label={copy.close}>
          <X size={20} />
        </button>
        <button onClick={() => setHidden(true)} className="ml-auto hidden items-center gap-1 rounded-full px-3 py-1.5 text-sm text-muted hover:bg-black/5 hover:text-ink lg:flex" aria-label={copy.hideAssistant}>
          {copy.hideAssistant.split(' ').slice(0, 1).join('')} <PanelRightClose size={16} />
        </button>
      </div>
      <div ref={listRef} className="flex-1 space-y-4 overflow-y-auto px-5 py-5" role="log"
        aria-label={locale === 'et' ? 'Assistendi sõnumid' : 'Assistant messages'} aria-live="polite" aria-relevant="additions text">
        {messages.map((m) =>
          m.from === 'user' ? (
            <div key={m.id} className="fade-up ml-8 rounded-2xl rounded-br-md bg-ink px-4 py-2.5 text-white">
              {m.text}
            </div>
          ) : (
            <div key={m.id} className="fade-up flex gap-2.5">
              <AgentAvatar id={m.agent!} size={28} />
              <div className="min-w-0">
                <p className="mb-1 text-xs font-medium text-muted">{copy.agentNames[m.agent!]}</p>
                <div className="rounded-2xl rounded-tl-md bg-canvas px-4 py-2.5 leading-relaxed">{m.typing ? <Typing locale={locale} /> : m.text}</div>
              </div>
            </div>
          ),
        )}
      </div>
      <div className="border-t border-line p-4">
        <div className="mb-3 flex flex-wrap gap-2">
          {(locale === 'et' ? SUGGESTED : ['What is margin?', 'What is Euribor?', 'What is APR?', 'How much can I borrow?']).map((s) => (
            <button key={s} onClick={() => submit(s)} className="rounded-full border border-line px-3 py-1.5 text-sm text-muted transition hover:border-accent hover:text-accent-deep">
              {s}
            </button>
          ))}
        </div>
        <form
          onSubmit={(e) => {
            e.preventDefault()
            submit(q)
          }}
          className="flex items-center gap-2 rounded-full border border-line bg-white py-1.5 pl-4 pr-1.5 focus-within:border-accent"
        >
          <input value={q} onChange={(e) => setQ(e.target.value)} placeholder={copy.askPlaceholder} className="min-w-0 flex-1 bg-transparent outline-none" aria-label={copy.askLabel} />
          <button type="submit" className="grid size-9 place-items-center rounded-full bg-accent text-white disabled:opacity-40" disabled={!q.trim()} aria-label={copy.send}>
            <Send size={16} />
          </button>
        </form>
      </div>
    </>
  )

  return (
    <>
      {hidden ? (
        <button
          onClick={() => setHidden(false)}
          className="fixed right-0 top-1/2 z-30 hidden -translate-y-1/2 flex-col items-center gap-3 rounded-l-2xl border border-r-0 border-line bg-white px-2 py-4 shadow-[0_10px_30px_-12px_rgba(0,0,0,0.25)] transition hover:pr-3 lg:flex"
          aria-label={copy.showAssistant}
        >
          <span className="relative">
            <AgentAvatar id={agent} size={34} />
            {unread > 0 && <span className="absolute -right-1 -top-1 grid size-4 place-items-center rounded-full bg-accent text-[0.6rem] font-bold text-white">{unread}</span>}
          </span>
          <PanelRightOpen size={16} className="text-muted" />
          <span className="text-xs font-medium text-muted [writing-mode:vertical-rl]">{copy.assistant}</span>
        </button>
      ) : (
        <aside className="fade-up sticky top-16 hidden h-[calc(100vh-4rem)] w-[380px] shrink-0 flex-col border-l border-line bg-white lg:flex">{body}</aside>
      )}

      {/* Mobile bottom sheet */}
      <div className="lg:hidden">
        {!open && (
          <button ref={openButtonRef} onClick={() => setOpen(true)} aria-label={copy.showAssistant} aria-expanded={false} className="fixed inset-x-3 bottom-3 z-40 flex items-center gap-3 rounded-3xl border border-line bg-white p-3 pr-4 text-left shadow-[0_10px_40px_-10px_rgba(0,0,0,0.25)]">
            <AgentAvatar id={agent} size={40} />
            <div className="min-w-0 flex-1">
              <p className="text-sm font-semibold">{copy.agentNames[agent]}</p>
              <p className="truncate text-sm text-muted">{last?.text ?? copy.chatHint}</p>
            </div>
            <ChevronUp size={20} className="text-muted" />
          </button>
        )}
        {open && (
          <div className="fixed inset-0 z-50 flex flex-col justify-end bg-black/30" onClick={() => setOpen(false)}>
            <div ref={dialogRef} role="dialog" aria-modal="true" aria-label={copy.assistant}
              className="fade-up flex h-[80vh] flex-col rounded-t-3xl bg-white" onClick={(e) => e.stopPropagation()}>
              <div className="mx-auto mt-2.5 h-1.5 w-10 rounded-full bg-line" />
              {body}
            </div>
          </div>
        )}
      </div>
    </>
  )
}
