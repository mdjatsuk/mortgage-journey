import { useEffect, useRef, useState } from 'react'
import { ArrowRight, Clock, FileCheck2, Landmark, ShieldCheck, Smartphone, UserRound, Send, Loader2 } from 'lucide-react'
import { Button, Card, Field, cx, inputCls } from '../components/ui'
import { appCopy, type Locale } from '../i18n'
import { authenticateWithSmartId } from '../lib/api'

const HERO_IMG = 'https://images.unsplash.com/photo-1772797583328-f83bc3f94f80?crop=entropy&cs=tinysrgb&fit=max&fm=jpg&q=80&w=1600'

export function Landing({ onStart, locale, hasJourney }: { onStart: () => void; locale: Locale; hasJourney: boolean }) {
  const copy = appCopy[locale]
  const steps = [
    { icon: UserRound, t: copy.steps[0], d: copy.stepDesc[0] },
    { icon: FileCheck2, t: copy.steps[1], d: copy.stepDesc[1] },
    { icon: Send, t: copy.steps[2], d: copy.stepDesc[2] },
    { icon: Landmark, t: copy.steps[3], d: copy.stepDesc[3] },
  ]

  return (
    <div className="mx-auto max-w-6xl px-4 pb-32 pt-4 sm:px-8 lg:pb-8 lg:pt-6">
      <section className="fade-up relative overflow-hidden rounded-[2rem] border border-[#dfe8e4] bg-[#101a17] text-white shadow-[0_18px_60px_-24px_rgba(7,26,22,0.7)]">
        <img src={HERO_IMG} alt={locale === 'et' ? 'Valgusküllane uus kodu' : 'Bright new home'} className="absolute inset-0 h-full w-full object-cover opacity-60" />
        <div className="absolute inset-0 bg-gradient-to-t from-[#0d1715] via-[#0d1715]/70 to-[#0d1715]/25" />
        <div className="relative flex min-h-[340px] flex-col justify-end p-6 sm:p-10 lg:min-h-[min(420px,50vh)] lg:p-12">
          <p className="mb-4 inline-flex w-fit items-center gap-2 rounded-full border border-white/15 bg-white/10 px-3 py-1.5 text-sm font-medium text-white/90 backdrop-blur-sm">
            <Clock size={15} /> {copy.appTitle} · {locale === 'et' ? 'taotlus 10 minutiga' : 'application in 10 minutes'}
          </p>
          <h1 className="max-w-3xl font-display text-4xl leading-[1.02] sm:text-5xl lg:text-6xl">
            {locale === 'et' ? 'Üks taotlus, ' : 'One application, '} <span className="text-[#bfe0d4]">{locale === 'et' ? 'mitu pakkumist.' : 'multiple offers.'}</span>
          </h1>
          <p className="mt-4 max-w-xl text-base leading-relaxed text-white/80 sm:text-lg">
            {copy.subheadline}
          </p>
          <div className="mt-7 flex flex-wrap items-center gap-x-6 gap-y-4">
            <Button onClick={onStart} className="border border-white/20 bg-white px-7 text-base !text-[#0d1715] shadow-sm hover:bg-[#e3eee9] hover:!text-[#0d1715]">
              {hasJourney ? copy.resume : copy.start} <ArrowRight size={20} />
            </Button>
            <span className="flex items-center gap-2 rounded-full border border-white/15 bg-white/5 px-3 py-2 text-sm text-white/75 backdrop-blur-sm">
              <ShieldCheck size={16} className="text-[#bfe0d4]" /> {copy.privacy}
            </span>
          </div>
        </div>
      </section>

      <ol className="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {steps.map((s, i) => (
          <li key={s.t} className="fade-up rounded-[1.5rem] border border-line bg-white/85 p-5 shadow-[0_12px_40px_-24px_rgba(16,24,23,0.35)] backdrop-blur-sm" style={{ animationDelay: `${i * 80}ms` }}>
            <div className="flex items-center justify-between">
              <span className="grid size-11 place-items-center rounded-2xl bg-accent-soft text-accent-deep"><s.icon size={20} /></span>
              <span className="font-display text-3xl text-[#c9c3b5]">0{i + 1}</span>
            </div>
            <p className="mt-4 text-base font-semibold text-ink">{s.t}</p>
            <p className="mt-1 text-sm leading-relaxed text-muted">{s.d}</p>
          </li>
        ))}
      </ol>
    </div>
  )
}

export function Login({ onDone, locale }: { onDone: (name: string, code: string) => void; locale: Locale }) {
  const copy = appCopy[locale]
  const [phase, setPhase] = useState<'code' | 'verify'>('code')
  const method = 'Smart-ID'
  const [code, setCode] = useState('')
  const [error, setError] = useState('')
  const valid = /^\\d{11}$/.test(code)

  const done = useRef(onDone)
  done.current = onDone
  useEffect(() => {
    if (phase !== 'verify') return
    const t = setTimeout(() => {
      void (async () => {
        try {
          const identity = await authenticateWithSmartId(code)
          done.current(identity.displayName, code)
        } catch (failure) {
          setError(failure instanceof Error ? failure.message : (locale === 'et' ? 'Sisselogimine ebaõnnestus' : 'Authentication failed'))
          setPhase('code')
        }
      })()
    }, 3500)
    return () => clearTimeout(t)
  }, [phase, code])

  return (
    <div className="mx-auto max-w-md px-4 py-12 sm:py-20">
      <Card className="fade-up">
        {phase === 'code' ? (
          <>
            <h1 className="font-display text-3xl">{copy.login}</h1>
            <div className="mt-6">
              <Field label={copy.personalCode}>
                <input inputMode="numeric" maxLength={11} value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))} className={cx(inputCls, 'tracking-widest')} />
              </Field>
            </div>
            {error && <p role="alert" className="mt-3 text-sm text-bad">{error}</p>}
            <p className="mt-3 text-xs text-muted">{locale === 'et' ? 'Demo: Smart-ID autentimine on simuleeritud.' : 'Demo: Smart-ID authentication is simulated.'}</p>
            <Button className="mt-6 w-full" disabled={!valid} onClick={() => setPhase('verify')}>
              {copy.continue}
            </Button>
          </>
        ) : (
          <div className="text-center">
            <span className="mx-auto grid size-14 place-items-center rounded-2xl bg-accent-soft text-accent-deep">
              <Smartphone size={26} />
            </span>
            <h1 className="mt-5 font-display text-3xl">{copy.verifyTitle}</h1>
            <p className="mt-2 text-muted">{locale === 'et' ? `Veendu, et ${method} rakenduses kuvatav kood on sama:` : `Make sure the code displayed in the ${method} app matches:`}</p>
            <p className="my-6 font-display text-6xl tracking-[0.2em] tabular-nums">4821</p>
            <p className="flex items-center justify-center gap-2 text-muted">
              <Loader2 size={18} className="animate-spin" /> {copy.waiting}
            </p>
            <button className="mt-6 text-sm text-muted underline underline-offset-4" onClick={() => setPhase('code')}>
              {copy.cancel}
            </button>
          </div>
        )}
      </Card>
    </div>
  )
}
