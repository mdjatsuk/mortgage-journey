import { useState, type ReactNode } from 'react'
import { ChevronDown, HelpCircle, AlertTriangle, BookOpenText, FileSearch, LineChart, MessageCircleQuestion } from 'lucide-react'
import type { AgentId } from '../data'
import type { Locale } from '../i18n'

export const cx = (...c: (string | false | null | undefined)[]) => c.filter(Boolean).join(' ')

export function Button({ children, variant = 'primary', className, ...p }: React.ButtonHTMLAttributes<HTMLButtonElement> & { variant?: 'primary' | 'ghost' | 'soft' }) {
  return (
    <button
      {...p}
      className={cx(
        'inline-flex items-center justify-center gap-2 rounded-full px-6 py-3.5 font-semibold transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent disabled:cursor-not-allowed disabled:opacity-40',
        variant === 'primary' && 'bg-accent text-white hover:bg-accent-deep',
        variant === 'soft' && 'bg-accent-soft text-accent-deep hover:bg-[#d4e6de]',
        variant === 'ghost' && 'text-muted hover:bg-black/5 hover:text-ink',
        className,
      )}
    >
      {children}
    </button>
  )
}

export function Card({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cx('rounded-3xl border border-line bg-white p-6 sm:p-8', className)}>{children}</div>
}

export function Chip({ tone = 'neutral', children }: { tone?: 'neutral' | 'accent' | 'warn' | 'bad'; children: ReactNode }) {
  return (
    <span
      className={cx(
        'inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-3 py-1 text-sm font-medium',
        tone === 'neutral' && 'bg-black/5 text-muted',
        tone === 'accent' && 'bg-accent-soft text-accent-deep',
        tone === 'warn' && 'bg-warn-soft text-warn',
        tone === 'bad' && 'bg-bad-soft text-bad',
      )}
    >
      {children}
    </span>
  )
}

export function Why({ children }: { children: ReactNode }) {
  const [open, setOpen] = useState(false)
  return (
    <div className="mt-6 rounded-2xl bg-canvas">
      <button onClick={() => setOpen(!open)} aria-expanded={open} className="flex w-full items-center gap-2 px-4 py-3 text-left font-medium text-accent-deep">
        <HelpCircle size={18} /> Miks me seda küsime?
        <ChevronDown size={18} className={cx('ml-auto transition', open && 'rotate-180')} />
      </button>
      {open && <p className="fade-up px-4 pb-4 text-muted leading-relaxed">{children}</p>}
    </div>
  )
}

export function Warn({ children, tone = 'warn' }: { children: ReactNode; tone?: 'warn' | 'bad' }) {
  return (
    <p role="status" className={cx('fade-up mt-3 flex items-start gap-2 rounded-2xl px-4 py-3 text-[0.95rem]', tone === 'warn' ? 'bg-warn-soft text-warn' : 'bg-bad-soft text-bad')}>
      <AlertTriangle size={18} className="mt-0.5 shrink-0" /> {children}
    </p>
  )
}

export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <label className="block">
      <span className="mb-2 block font-medium">{label}</span>
      {children}
      {hint && <span className="mt-1.5 block text-sm text-muted">{hint}</span>}
    </label>
  )
}

export const inputCls =
  'w-full rounded-2xl border border-line bg-white px-4 py-3.5 text-lg outline-none transition focus:border-accent focus:ring-4 focus:ring-accent/15'

export function MoneyInput({ value, onChange, step = 1, suffix = '€' }: { value: number; onChange: (n: number) => void; step?: number; suffix?: string }) {
  return (
    <div className="relative">
      <input
        type="number"
        inputMode="decimal"
        step={step}
        min={0}
        value={Number.isFinite(value) ? value : ''}
        onChange={(e) => onChange(e.target.value === '' ? 0 : Number(e.target.value))}
        className={cx(inputCls, 'pr-12 tabular-nums')}
      />
      <span className="pointer-events-none absolute right-4 top-1/2 -translate-y-1/2 text-muted">{suffix}</span>
    </div>
  )
}

export function Options({ options, value, onChange, columns = 1 }: { options: readonly string[]; value: string; onChange: (v: string) => void; columns?: 1 | 2 }) {
  return (
    <div role="radiogroup" className={cx('grid gap-2', columns === 2 && 'sm:grid-cols-2')}>
      {options.map((o) => (
        <button
          key={o}
          role="radio"
          aria-checked={value === o}
          onClick={() => onChange(o)}
          className={cx(
            'flex items-center gap-3 rounded-2xl border px-4 py-3 text-left transition',
            value === o ? 'border-accent bg-accent-soft text-accent-deep' : 'border-line bg-white hover:border-[#c9c3b5]',
          )}
        >
          <span className={cx('grid size-5 shrink-0 place-items-center rounded-full border-2', value === o ? 'border-accent' : 'border-[#c9c3b5]')}>
            {value === o && <span className="size-2.5 rounded-full bg-accent" />}
          </span>
          {o}
        </button>
      ))}
    </div>
  )
}

export function Select({ options, value, onChange, placeholder = 'Vali…' }: { options: readonly string[]; value: string; onChange: (v: string) => void; placeholder?: string }) {
  return (
    <div className="relative">
      <select value={value} onChange={(e) => onChange(e.target.value)} className={cx(inputCls, 'appearance-none pr-10', !value && 'text-muted')}>
        <option value="">{placeholder}</option>
        {options.map((o) => (
          <option key={o}>{o}</option>
        ))}
      </select>
      <ChevronDown size={18} className="pointer-events-none absolute right-4 top-1/2 -translate-y-1/2 text-muted" />
    </div>
  )
}

export function YesNo({ value, onChange }: { value: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="inline-flex rounded-full bg-black/5 p-1">
      {[false, true].map((v) => (
        <button key={String(v)} onClick={() => onChange(v)} className={cx('rounded-full px-6 py-2 font-medium transition', value === v ? 'bg-white shadow-sm' : 'text-muted')}>
          {v ? 'Jah' : 'Ei'}
        </button>
      ))}
    </div>
  )
}

const AGENT_ICON = { intake: MessageCircleQuestion, document: FileSearch, analysis: LineChart, explainer: BookOpenText }
const AGENT_BG = { intake: 'bg-accent-soft text-accent-deep', document: 'bg-[#e8e6f3] text-[#3f3a73]', analysis: 'bg-warn-soft text-warn', explainer: 'bg-[#e6eef6] text-[#28506f]' }

export function AgentAvatar({ id, size = 36 }: { id: AgentId; size?: number }) {
  const Icon = AGENT_ICON[id]
  return (
    <span className={cx('grid shrink-0 place-items-center rounded-full', AGENT_BG[id])} style={{ width: size, height: size }}>
      <Icon size={size * 0.5} />
    </span>
  )
}

export function Typing({ locale = 'et' }: { locale?: Locale }) {
  return (
    <span className="typing inline-flex gap-1" role="status">
      <span className="sr-only">{locale === 'en' ? 'Assistant is typing' : 'Assistent kirjutab'}</span>
      <span aria-hidden="true" className="size-1.5 rounded-full bg-current" />
      <span aria-hidden="true" className="size-1.5 rounded-full bg-current" />
      <span aria-hidden="true" className="size-1.5 rounded-full bg-current" />
    </span>
  )
}

export const clamp = (n: number, min: number, max: number) => Math.min(max, Math.max(min, Number.isFinite(n) ? n : min))

// Slider with a value you can click and type into; both stay in sync
export function SliderNum({ label, value, onChange, min, max, step = 1, sliderMin, sliderMax, suffix, note, format = (n) => n.toLocaleString('et-EE') }: { label: ReactNode; value: number; onChange: (n: number) => void; min: number; max: number; step?: number; sliderMin?: number; sliderMax?: number; suffix: string; note?: string; format?: (n: number) => string }) {
  const [draft, setDraft] = useState<string | null>(null)
  const commit = () => {
    if (draft === null) return
    const n = Number(draft.replace(/\s/g, '').replace(',', '.'))
    if (draft.trim() !== '' && Number.isFinite(n)) onChange(clamp(n, min, max))
    setDraft(null)
  }
  const shown = draft ?? format(value)
  return (
    <div>
      <div className="mb-2 flex items-baseline justify-between gap-3">
        <span className="font-medium">{label}</span>
        <span className="flex items-baseline gap-2">
          {note && <span className="text-sm text-muted">{note}</span>}
          <span className="flex items-center rounded-xl border border-line bg-white px-2.5 py-1 transition hover:border-[#c9c3b5] focus-within:border-accent focus-within:ring-4 focus-within:ring-accent/15">
            <input
              inputMode="decimal"
              value={shown}
              onFocus={(e) => {
                setDraft(String(value))
                requestAnimationFrame(() => e.target.select())
              }}
              onChange={(e) => setDraft(e.target.value)}
              onBlur={commit}
              onKeyDown={(e) => e.key === 'Enter' && (e.target as HTMLInputElement).blur()}
              className="bg-transparent text-right text-lg font-semibold tabular-nums outline-none"
              style={{ width: `${Math.max(3, shown.length + 1)}ch` }}
            />
            <span className="ml-1 text-muted">{suffix}</span>
          </span>
        </span>
      </div>
      <input type="range" min={sliderMin ?? min} max={Math.max(sliderMax ?? max, value)} step={step} value={value} onChange={(e) => onChange(+e.target.value)} />
    </div>
  )
}

export function Term({ children, onAsk }: { children: string; onAsk: (q: string) => void }) {
  return (
    <button onClick={() => onAsk(`Mis on ${children.toLowerCase()}?`)} className="underline decoration-dotted decoration-accent underline-offset-4 hover:text-accent-deep" title="Küsi Selgitajalt">
      {children}
    </button>
  )
}
