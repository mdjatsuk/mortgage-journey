import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { type ChatMsg } from '../../components/Shell'
import { BANKS, DOCS, EMPTY_APP, answer, type AgentId, type AppState, type Application, type Bank, type Doc } from '../../data'
import type { Locale } from '../../i18n'
import { useEuribor } from '../../lib/loan'
import type { ScenarioOffer } from '../../lib/api'
import { askCopilot } from '../../lib/api'
import { REQUIRED, isKnown } from '../../lib/extract'
import { useMockEventStream, type BankEvent } from '../../lib/events'
import { scoreOffers, type Scored } from '../../screens/Offers'

export type Screen = 'landing' | 'login' | 'intake' | 'review' | 'status' | 'offers' | 'decision'

export const SCREEN_ORDER: Screen[] = ['landing', 'login', 'intake', 'review', 'status', 'offers', 'decision']

export const STEPPER: Record<Screen, number> = {
  landing: -1,
  login: -1,
  intake: 0,
  review: 1,
  status: 2,
  offers: 2,
  decision: 3,
}

export const SCREEN_AGENT: Record<Screen, AgentId> = {
  landing: 'intake',
  login: 'intake',
  intake: 'intake',
  review: 'intake',
  status: 'analysis',
  offers: 'explainer',
  decision: 'explainer',
}

const INTRO: Partial<Record<Screen, [AgentId, string]>> = {
  landing: ['intake', 'Tere! Olen sinu Andmete assistent. Küsi minult julgelt, kui mõni sõna on võõras.'],
  review: ['intake', 'Peaaegu valmis! Vaata andmed üle ja vali, millistele pankadele need saadame.'],
  offers: ['explainer', 'Järjestasin pakkumised KKM järgi – see näitab laenu tegelikku kogukulu koos tasudega.'],
  decision: ['explainer', 'Hea valik! Siit edasi suhtled otse pangaga – mina olen kõrval, kui midagi vaja selgitada.'],
}

function load<T>(key: string, fallback: T): T {
  try {
    const value = localStorage.getItem(key)
    return value ? (JSON.parse(value) as T) : fallback
  } catch {
    return fallback
  }
}

export function useMortgageJourney() {
  const location = useLocation()
  const navigate = useNavigate()

  const screen = useMemo(() => {
    const route = location.pathname.replace('/', '') || 'landing'
    const normalized = route === 'start' ? 'landing' : route === 'documents' ? 'intake' : route
    return normalized as Screen
  }, [location.pathname])

  const [locale, setLocale] = useState<Locale>(() => (localStorage.getItem('kl.lang') === 'en' ? 'en' : 'et'))
  const [appState, setAppState] = useState<AppState>(() => load('kl.state', 'draft'))
  const [app, setApp] = useState<Application>(() => ({ ...EMPTY_APP, ...load('kl.app', EMPTY_APP) }))
  const [docs, setDocs] = useState<Doc[]>(() => load('kl.docs', DOCS))
  const [banks, setBanks] = useState<Bank[]>(() => load('kl.banks', [...BANKS]))
  const [chosen, setChosen] = useState<Bank | null>(() => load('kl.chosen', null))
  const [backendOffers, setBackendOffers] = useState<ScenarioOffer[]>(() => load('kl.backendOffers', []))
  const [loading, setLoading] = useState(false)
  const [messages, setMessages] = useState<ChatMsg[]>([])
  const euribor = useEuribor()
  const id = useRef(0)

  const setScreen = useCallback(
    (next: Screen) => {
      const path = next === 'landing' ? '/' : `/${next}`
      navigate(path)
    },
    [navigate],
  )

  useEffect(() => {
    const payload: Record<string, unknown> = { screen, state: appState, app, docs, banks, chosen, backendOffers, lang: locale }
    Object.entries(payload).forEach(([key, value]) => localStorage.setItem(`kl.${key}`, JSON.stringify(value)))
  }, [screen, appState, app, docs, banks, chosen, backendOffers, locale])

  useEffect(() => {
    document.documentElement.lang = locale
  }, [locale])

  const say = useCallback((agent: AgentId, text: string, delay = 700) => {
    const msgId = ++id.current
    setMessages((current) => [...current, { id: msgId, from: 'agent', agent, text: '', typing: true }])
    setTimeout(() => {
      setMessages((current) => current.map((message) => (message.id === msgId ? { ...message, text, typing: false } : message)))
    }, delay)
  }, [])

  const ask = useCallback(
    (question: string) => {
      setMessages((current) => [...current, { id: ++id.current, from: 'user', text: question }])
      void askCopilot(question, locale)
        .then((response) => say('explainer', response.message, 900))
        .catch(() => say('explainer', answer(question), 900))
    },
    [locale, say],
  )

  const onEvent = useCallback(
    (event: BankEvent) => say(event.agent, event.text, event.agent === 'analysis' && event.status === 'offer' ? 1200 : 600),
    [say],
  )

  const stream = useMockEventStream(onEvent)

  useEffect(() => {
    if (!['sent_to_banks', 'offers_partial'].includes(appState)) return

    const statuses = stream.statuses
    const anyOffer = banks.some((bank) => statuses[bank] === 'offer')
    const allDone = banks.every((bank) => ['offer', 'declined', 'timeout'].includes(statuses[bank]))

    if (allDone) {
      setAppState('offers_ready')
    } else if (anyOffer) {
      setAppState('offers_partial')
    }
  }, [stream.statuses, appState, banks])

  useEffect(() => {
    const intro = INTRO[screen]
    if (intro) {
      say(intro[0], intro[1], 500)
    }

    if (screen === 'offers') {
      setLoading(true)
      const timer = setTimeout(() => setLoading(false), 900)
      return () => clearTimeout(timer)
    }

    window.scrollTo({ top: 0 })
  }, [screen, say])

  const back = useCallback(() => {
    const currentIndex = SCREEN_ORDER.indexOf(screen)
    const previousScreen = SCREEN_ORDER[Math.max(0, currentIndex - 1)]

    const fallbackByScreen: Partial<Record<Screen, Screen>> = {
      decision: 'offers',
      offers: 'status',
      status: 'review',
      review: 'intake',
      intake: 'login',
    }

    const target = fallbackByScreen[screen] ?? previousScreen
    setScreen(target)
  }, [screen, setScreen])

  const showBack = ['review', 'status', 'offers', 'decision'].includes(screen)

  useEffect(() => {
    if (!(screen in STEPPER)) {
      setScreen('intake')
    }
  }, [screen, setScreen])

  const set = useCallback((patch: Partial<Application>) => {
    setApp((current) => ({ ...current, ...patch }))
  }, [])

  const ranked = scoreOffers(banks, stream.statuses, euribor.rate, app.laenusumma, app.laenu_tahtaeg_aastates)
  const chosenOffer: Scored | undefined = ranked.find((offer) => offer.bank === chosen) ?? ranked[0]
  const lastEventAgent = stream.events.at(-1)?.agent
  const agent = screen === 'status' && lastEventAgent ? lastEventAgent : SCREEN_AGENT[screen] ?? 'intake'

  const requiredDocuments = docs.filter((document) => !document.optional)
  const givenRequirements = REQUIRED.filter((field) => isKnown(app, field.key)).length + requiredDocuments.filter((document) => document.status === 'verified').length
  const progress = screen === 'intake' ? Math.round((givenRequirements / (REQUIRED.length + requiredDocuments.length)) * 100) : 100

  return {
    app,
    appState,
    ask,
    back,
    banks,
    chosen,
    chosenOffer,
    backendOffers,
    setBackendOffers,
    docs,
    euribor,
    loading,
    locale,
    messages,
    progress,
    screen,
    set,
    setBanks,
    setChosen,
    setDocs,
    setLocale,
    setScreen,
    showBack,
    stream,
    agent,
    say,
    setAppState,
    ranking: ranked,
  }
}
