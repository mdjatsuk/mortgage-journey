import { askMortgageGuidance } from '../../lib/agent'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { type ChatMsg } from '../../components/Shell'
import { BANKS, DOCS, EMPTY_APP, answer, answerEnglish, type AgentId, type AppState, type Application, type Bank, type Doc } from '../../data'
import type { Locale } from '../../i18n'
import { useEuribor } from '../../lib/loan'
import { REQUIRED, isKnown } from '../../lib/extract'
import { localizeBankEvent, useMockEventStream, type BankEvent } from '../../lib/events'
import { getApiToken } from '../../lib/api'
import { scoreOffers, type Scored } from '../../screens/Offers'

export type Screen = 'landing' | 'login' | 'intake' | 'review' | 'status' | 'offers' | 'decision' | 'application'

export const SCREEN_ORDER: Screen[] = ['landing', 'intake', 'login', 'application']

export const STEPPER: Record<Screen, number> = {
  landing: 0,
  login: 1,
  intake: 0,
  review: 0,
  status: 1,
  offers: 1,
  decision: 2,
  application: 2,
}

export const SCREEN_AGENT: Record<Screen, AgentId> = {
  landing: 'intake',
  login: 'intake',
  intake: 'intake',
  review: 'intake',
  status: 'analysis',
  offers: 'explainer',
  decision: 'explainer',
  application: 'document',
}

const INTRO: Partial<Record<Screen, [AgentId, string]>> = {
  landing: ['intake', 'Tere! Olen sinu Andmete assistent.'],
  review: ['intake', 'Peaaegu valmis! Vaata andmed üle ja vali, millistele pankadele need saadame.'],
  offers: ['explainer', 'Järjestasin pakkumised KKM järgi – see näitab laenu tegelikku kogukulu koos tasudega.'],
  decision: ['explainer', 'Hea valik! Siit edasi suhtled otse pangaga – mina olen kõrval, kui midagi vaja selgitada.'],
}

const INTRO_TRANSLATIONS: Record<string, string> = {
  'Järjestasin pakkumised KKM järgi – see näitab laenu tegelikku kogukulu koos tasudega.': 'I ranked the offers by APR, which shows the total cost of the loan including fees.',
  'Hea valik! Siit edasi suhtled otse pangaga – mina olen kõrval, kui midagi vaja selgitada.': 'Good choice! From here you will communicate directly with the bank, and I will be here if you need an explanation.',
  'Peaaegu valmis! Vaata andmed üle ja vali, millistele pankadele need saadame.': 'Almost ready! Review the details and choose which banks should receive them.',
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

  // A normal browser refresh must never silently destroy the application.
  const [locale, setLocale] = useState<Locale>(() => load('kl.lang', 'et'))
  const [appState, setAppState] = useState<AppState>(() => load('kl.state', 'draft'))
  const [app, setApp] = useState<Application>(() => {
    const stored = load('kl.app', EMPTY_APP)
    return { ...EMPTY_APP, ...stored, ...(getApiToken() ? {} : { nimi: '', isikukood: '' }) }
  })
  const [docs, setDocs] = useState<Doc[]>(() => {
    return load('kl.docs', DOCS.map((doc) => ({ ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined, optional: true })))
  })
  const [banks, setBanks] = useState<Bank[]>(() => load('kl.banks', [...BANKS]))
  const [chosen, setChosen] = useState<Bank | null>(() => load('kl.chosen', null))
  const [loading, setLoading] = useState(false)
  const [messages, setMessages] = useState<ChatMsg[]>([])
  const euribor = useEuribor()
  const id = useRef(0)
  const introScreen = useRef<Screen | null>(null)
  const hasJourney = useMemo(() => {
    try {
      const chat = JSON.parse(localStorage.getItem('kl.intakeChat') ?? 'null') as { msgs?: unknown[] } | null
      return Boolean(chat?.msgs?.length || app.teada?.length || appState !== 'draft')
    } catch {
      return Boolean(app.teada?.length || appState !== 'draft')
    }
  }, [app.teada, appState])

  const setScreen = useCallback(
    (next: Screen) => {
      const path = next === 'landing' ? '/' : `/${next}`
      navigate(path)
    },
    [navigate],
  )

  const resetJourney = useCallback(() => {
    Object.keys(localStorage).filter((key) => key.startsWith('kl.') && key !== 'kl.lang')
      .forEach((key) => localStorage.removeItem(key))
    Object.keys(sessionStorage).filter((key) => key.startsWith('kl.'))
      .forEach((key) => sessionStorage.removeItem(key))
    localStorage.removeItem('kodulaen.events')
    setAppState('draft')
    setApp({ ...EMPTY_APP })
    setDocs(DOCS.map((doc) => ({ ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined, optional: true })))
    setBanks([...BANKS])
    setChosen(null)
    setMessages([])
    navigate('/', { replace: true })
  }, [navigate])

  useEffect(() => {
    const payload: Record<string, unknown> = { screen, state: appState, app, docs, banks, chosen, lang: locale }
    Object.entries(payload).forEach(([key, value]) => localStorage.setItem(`kl.${key}`, JSON.stringify(value)))
  }, [screen, appState, app, docs, banks, chosen, locale])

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
      // Existing backend MortgageGuidanceAgent may call authenticated, read-only
      // application/offers/document tools. No mutations are exposed to the model.
      void askMortgageGuidance(question, locale)
        .then((response) => say('explainer', response, 180))
        .catch(() => say('explainer', locale === 'en' ? answerEnglish(question) : answer(question), 180))
    },
    [locale, say],
  )

  const onEvent = useCallback(
    (event: BankEvent) => {
      const localized = localizeBankEvent(event, locale)
      say(localized.agent, localized.text, localized.agent === 'analysis' && localized.status === 'offer' ? 1200 : 600)
    },
    [locale, say],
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
    if (intro && introScreen.current !== screen) {
      introScreen.current = screen
      const englishIntro: Partial<Record<Screen, string>> = {
        landing: 'Hello! I am your Data Assistant.',
        review: 'Almost ready! Review the details and choose which banks should receive them.',
        offers: 'I ranked the offers by APR, which shows the total cost of the loan including fees.',
        decision: 'Good choice! From here you will communicate directly with the bank.',
      }
      say(intro[0], locale === 'et' ? intro[1] : (englishIntro[screen] ?? intro[1]), 500)
    }

    if (screen === 'offers') {
      setLoading(true)
      const timer = setTimeout(() => setLoading(false), 900)
      return () => clearTimeout(timer)
    }

    window.scrollTo({ top: 0 })
  }, [screen, say])

  useEffect(() => {
    if (locale !== 'en') return
    setMessages((current) => current.map((message) => {
      if (message.from !== 'agent' || !message.text) return message
      const eventText = localizeBankEvent({ at: 0, bank: 'Luminor', status: 'processing', agent: message.agent ?? 'explainer', text: message.text }, locale).text
      return { ...message, text: INTRO_TRANSLATIONS[eventText] ?? eventText }
    }))
  }, [locale])

  const back = useCallback(() => {
    const currentIndex = SCREEN_ORDER.indexOf(screen)
    const previousScreen = SCREEN_ORDER[Math.max(0, currentIndex - 1)]

    const fallbackByScreen: Partial<Record<Screen, Screen>> = {
      decision: 'offers',
      offers: 'intake',
      status: 'intake',
      review: 'intake',
      application: 'login',
      login: 'intake',
      intake: 'landing',
    }

    const target = fallbackByScreen[screen] ?? previousScreen
    setScreen(target)
  }, [screen, setScreen])

  const showBack = ['login', 'application'].includes(screen)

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
  const guestFields = ['kinnisvara_ostu_muugi_hind', 'omafinantseering', 'kinnisvara_tyyp', 'asukoht', 'laenu_tahtaeg_aastates', 'igakuine_netosissetulek', 'praegused_laenumaksed'] as const
  const givenRequirements = guestFields.filter((field) => isKnown(app, field)).length + requiredDocuments.filter((document) => document.status === 'verified').length
  // Three actual milestones: scenario completed (first third), offer selection
  // and identity (second third), authenticated application (final third).
  // Avoid presenting a made-up 85% "application readiness" before submission.
  const progress = appState === 'submitted' ? 100
    : screen === 'landing' ? 0
      : screen === 'intake' ? Math.round(
          givenRequirements / (guestFields.length + requiredDocuments.length) * 33)
        : screen === 'login' ? 60
          : screen === 'application' ? 67 : screen === 'offers' ? 45 : 33

  return {
    app,
    appState,
    ask,
    back,
    banks,
    chosen,
    chosenOffer,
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
    hasJourney,
    resetJourney,
    say,
    setAppState,
    ranking: ranked,
  }
}
