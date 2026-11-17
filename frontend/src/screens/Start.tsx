import { useEffect, useRef, useState } from 'react'
import { ArrowRight, Check, FileCheck2, Landmark, LockKeyhole, MessageCircle, Send, ShieldCheck, Smartphone, Sparkles, Loader2 } from 'lucide-react'
import { Button, Card, Field, cx, inputCls } from '../components/ui'
import { appCopy, type Locale } from '../i18n'
import { authenticateWithSmartId } from '../lib/api'

/** Clear landing page before the multi-step mortgage flow. The user's first message
 * is passed to intake so that the welcome prompt actually starts a conversation. */
export function Landing({ onStart, onNewJourney, locale, hasJourney }: {
  onStart: (message?: string) => void
  onNewJourney: () => void
  locale: Locale
  hasJourney: boolean
}) {
  const en = locale === 'en'
  const [message, setMessage] = useState('')
  const examples = en
    ? ['I want to buy a €220,000 apartment in Tallinn',
       'I have €40,000 saved for a down payment',
       'What should I know before taking a mortgage?']
    : ['Soovin osta Tallinnas 220 000 € korteri',
       'Mul on sissemakseks säästetud 40 000 €',
       'Mida peaksin enne kodulaenu võtmist teadma?']
  const steps = en
    ? [
      ['01', 'Tell us your plan', 'Write naturally. No complicated form to start.'],
      ['02', 'Compare your options', 'See calculations and why an option may not qualify.'],
      ['03', 'Continue your application', 'Select a bank, sign in and attach documents.'],
    ]
    : [
      ['01', 'Räägi oma plaanist', 'Alustamiseks piisab tavalisest vestlusest.'],
      ['02', 'Võrdle võimalusi', 'Näed arvutusi ja põhjuseid, miks pakkumine ei pruugi sobida.'],
      ['03', 'Kinnita demotaotlus', 'Vali näidispank, logi demorežiimis sisse ja lisa dokumendid.'],
    ]

  const start = (text = message) => onStart(text.trim() || undefined)

  return (
    <div className="mx-auto max-w-7xl px-2 pb-16 pt-5 sm:px-5 lg:pt-9">
      <section className="relative isolate overflow-hidden rounded-[2rem] border border-[#cbded5] bg-[#e8f2ed] px-5 py-8 shadow-[0_30px_100px_-60px_rgba(23,76,59,0.45)] sm:px-9 sm:py-12 lg:px-14 lg:py-16">
        <div className="pointer-events-none absolute -right-36 -top-52 size-[520px] rounded-full border-[95px] border-white/40" aria-hidden="true" />
        <div className="pointer-events-none absolute -bottom-48 left-[30%] size-[440px] rounded-full bg-white/35 blur-[65px]" aria-hidden="true" />
        <div className="relative grid items-center gap-12 lg:grid-cols-[minmax(0,1.1fr)_minmax(300px,.8fr)]">
          <div className="min-w-0">
            <p className="inline-flex items-center gap-2 rounded-full border border-accent/20 bg-white/70 px-3.5 py-2 text-xs font-semibold uppercase tracking-[0.13em] text-accent-deep">
              <Sparkles size={15} /> {en ? 'A simpler way to find a home loan' : 'Kodulaenu taotlemine, lihtsamalt'}
            </p>
            <h1 className="mt-6 max-w-3xl font-display text-[clamp(2.55rem,5.4vw,4.6rem)] font-semibold leading-[1.05] tracking-[-0.045em] text-[#153a30]">
              {en ? 'Find the right home loan.' : 'Leia sobiv kodulaen.'}
            </h1>
            <p className="mt-5 max-w-xl text-lg leading-[1.55] text-[#476259]">
              {en
                ? 'One conversation to explore your options. Tell the assistant what you have in mind, compare indicative offers and continue when you are ready.'
                : 'Üks vestlus, et leida endale sobiv lahendus. Räägi oma koduplaanist, võrdle eelpakkumisi ja jätka sobiva valikuga.'}
            </p>
            <form className="mt-8 max-w-2xl rounded-[1.65rem] border border-[#cadbd2] bg-white p-2.5 shadow-[0_22px_55px_-36px_rgba(16,72,54,.55)]"
              onSubmit={(event) => { event.preventDefault(); start() }}>
              <label htmlFor="welcome-message" className="block px-3 pt-3 text-sm font-semibold text-[#244c40]">
                <MessageCircle size={17} className="mr-2 inline" />
                {en ? 'How can I help you find your new home?' : 'Millist kodu sa otsid?'}
              </label>
              <textarea id="welcome-message" rows={2} value={message}
                onChange={(event) => setMessage(event.target.value)}
                placeholder={en
                  ? 'E.g. I am looking for a flat in Tallinn, around €200,000…'
                  : 'Näiteks: otsin Tallinnas korterit hinnaga umbes 200 000 €…'}
                className="mt-1 block min-h-24 w-full resize-y rounded-xl bg-transparent px-3 py-3 text-base text-ink outline-none placeholder:text-muted/70 focus-visible:ring-2 focus-visible:ring-accent/40"
              />
              <div className="flex flex-wrap items-center justify-between gap-3 border-t border-line px-2 pt-3">
                <span className="px-1 text-xs text-muted">
                  <LockKeyhole size={13} className="mr-1 inline" />
                  {en ? 'Explore offers before signing in' : 'Alusta ilma sisse logimata'}
                </span>
                <Button type="submit" className="min-h-12 px-6">
                  {message.trim() ? (en ? 'Ask Copilot' : 'Küsi assistendilt') : (hasJourney ? (en ? 'Continue' : 'Jätka') : (en ? 'Start a conversation' : 'Alusta vestlust'))}
                  {message.trim() ? <Send size={17} /> : <ArrowRight size={18} />}
                </Button>
              </div>
            </form>
            {hasJourney && <button type="button" onClick={onNewJourney}
              className="mt-4 text-sm font-semibold text-[#275848] underline underline-offset-4">
              {en ? 'Start a completely new demo application' : 'Alusta täiesti uut demotaotlust'}
            </button>}
            <div className="mt-5 max-w-2xl">
              <p className="mb-2.5 text-xs font-semibold uppercase tracking-wider text-[#55746a]">
                {en ? 'Or start with an example' : 'Või alusta näitega'}
              </p>
              <div className="flex flex-wrap gap-2">
                {examples.map((example) =>
                  <button key={example} onClick={() => start(example)} type="button"
                    className="rounded-full border border-[#c8dbd0] bg-white/75 px-3.5 py-2 text-left text-sm text-[#275848] transition hover:-translate-y-0.5 hover:border-accent hover:bg-white hover:shadow-md">
                    {example} <ArrowRight size={13} className="ml-1 inline" />
                  </button>)}
              </div>
            </div>
          </div>
          <div className="relative mx-auto w-full max-w-[410px]">
            <div className="absolute -inset-4 rounded-[2.5rem] border border-white/50" aria-hidden="true" />
            <div className="relative overflow-hidden rounded-[2rem] border border-white/80 bg-white/95 p-6 shadow-[0_35px_80px_-40px_rgba(14,70,52,.45)] sm:p-7">
              <div className="flex items-center gap-3 border-b border-line pb-5">
                <span className="grid size-11 place-items-center rounded-2xl bg-accent-soft text-accent-deep"><Sparkles size={22}/></span>
                <div>
                  <p className="font-semibold text-[#1b4136]">{en ? 'Your mortgage assistant' : 'Sinu kodulaenu assistent'}</p>
                  <p className="text-xs text-muted">{en ? 'By your side, step by step' : 'Sinu kõrval igal sammul'}</p>
                </div>
              </div>
              <ol className="mt-6 space-y-6">
                {steps.map(([number, title, description], index) =>
                  <li key={number} className="relative flex gap-3">
                    {index < 2 && <span className="absolute left-[18px] top-9 h-12 w-px bg-[#dbe8df]" aria-hidden="true" />}
                    <span className="z-10 grid size-9 shrink-0 place-items-center rounded-full bg-accent-soft text-xs font-bold text-accent-deep">{number}</span>
                    <div className="pb-1">
                      <p className="font-semibold text-[#20483c]">{title}</p>
                      <p className="mt-1 text-sm leading-relaxed text-muted">{description}</p>
                    </div>
                  </li>)}
              </ol>
              <div className="mt-6 flex items-start gap-2 rounded-2xl bg-[#eef6f1] px-4 py-3 text-xs leading-relaxed text-[#446859]">
                <ShieldCheck size={17} className="shrink-0 text-accent" />
                <span>{en
                  ? 'All calculations are preliminary. You choose the offer and confirm any application changes.'
                  : 'Arvutused on esialgsed. Pakkumise ja taotluse muudatused kinnitad alati ise.'}</span>
              </div>
            </div>
          </div>
        </div>
      </section>
      <div className="mx-auto mt-6 grid max-w-5xl gap-4 sm:grid-cols-3">
        {(en ? [
          ['A conversation, not a questionnaire', 'Ask follow-up questions at any time.'],
          ['Clear comparisons', 'See monthly costs and preliminary eligibility checks.'],
          ['Your decision', 'Select any offer that meets the modeled conditions.'],
        ] : [
          ['Vestlus, mitte küsimustik', 'Küsi ja täpsusta endale sobivas tempos.'],
          ['Selge võrdlus', 'Näed kuumakseid ja esialgset sobivuskontrolli.'],
          ['Sina otsustad', 'Vali endale sobiv tingimustele vastav pakkumine.'],
        ]).map(([heading, sub]) =>
          <div key={heading} className="flex items-start gap-3 rounded-2xl border border-line/80 bg-white/80 p-4">
            <span className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-full bg-accent-soft text-accent-deep"><Check size={16} /></span>
            <div><p className="text-sm font-semibold">{heading}</p><p className="mt-1 text-xs leading-relaxed text-muted">{sub}</p></div>
          </div>)}
      </div>
    </div>
  )
}

export function Login({ onDone, locale }: { onDone: (name: string, code: string) => void | Promise<void>; locale: Locale }) {
  const copy = appCopy[locale]
  const [phase, setPhase] = useState<'code' | 'verify'>('code')
  const method = 'Smart-ID'
  const [code, setCode] = useState('')
  const [error, setError] = useState('')
  const valid = /^\d{11}$/.test(code)

  const done = useRef(onDone)
  done.current = onDone
  useEffect(() => {
    if (phase !== 'verify') return
    const t = setTimeout(() => {
      void (async () => {
        try {
          const identity = await authenticateWithSmartId(code)
          await done.current(identity.displayName, code)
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
                <p className="mb-2 text-xs text-muted">{locale === 'et'
                  ? 'Demo Smart-ID. Kasuta ainult väljamõeldud 11-kohalist näidiskoodi, mitte oma isikukoodi. Päris Smart-ID kinnitust ei toimu.'
                  : 'Demo Smart-ID. Enter an invented 11-digit test code, not your real personal ID. No real Smart-ID verification takes place.'}</p>
                <input inputMode="numeric" maxLength={11} value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))} className={cx(inputCls, 'tracking-widest')} />
              </Field>
            </div>
            {error && <p role="alert" className="mt-3 text-sm text-bad">{error}</p>}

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
            <p className="mt-2 text-muted">{locale === 'et'
              ? 'Simuleeritud kinnitamine — päris Smart-ID rakendust ei kasutata.'
              : 'Simulated confirmation — no real Smart-ID app is used.'}</p>
            <p className="my-6 text-sm text-muted">{locale === 'et' ? 'Palun oota kinnituse lõpuni.' : 'Please wait for confirmation.'}</p>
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
