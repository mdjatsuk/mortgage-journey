import { askMortgageGuidance } from '../../lib/agent'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { type ChatMsg } from '../../components/Shell'
import { DOCS, EMPTY_APP, answer, answerEnglish, type AgentId, type AppState, type Application, type Bank, type Doc } from '../../data'
import type { Locale } from '../../i18n'
import { isKnown } from '../../lib/extract'
import { getApiToken } from '../../lib/api'

export type Screen = 'landing' | 'intake' | 'login' | 'application'
export const SCREEN_ORDER: Screen[] = ['landing', 'intake', 'login', 'application']
export const STEPPER: Record<Screen, number> = {
  landing: 0, intake: 0, login: 1, application: 2,
}
export const SCREEN_AGENT: Record<Screen, AgentId> = {
  landing: 'intake', intake: 'intake', login: 'intake', application: 'document',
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
    return route === 'start' ? 'landing'
      : (['landing', 'intake', 'login', 'application'].includes(route) ? route as Screen : 'intake')
  }, [location.pathname])
  const [locale, setLocale] = useState<Locale>(() => load('kl.lang', 'et'))
  const [appState, setAppState] = useState<AppState>(() => load('kl.state', 'draft'))
  const [app, setApp] = useState<Application>(() => {
    const stored = load('kl.app', EMPTY_APP)
    return { ...EMPTY_APP, ...stored, ...(getApiToken() ? {} : { nimi: '', isikukood: '' }) }
  })
  const [docs, setDocs] = useState<Doc[]>(() =>
    load('kl.docs', DOCS.map((doc) => ({ ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined, optional: true }))))
  const [chosen, setChosen] = useState<Bank | null>(() => load('kl.chosen', null))
  const [messages, setMessages] = useState<ChatMsg[]>([])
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

  const setScreen = useCallback((next: Screen) => {
    navigate(next === 'landing' ? '/' : `/${next}`)
  }, [navigate])

  const resetJourney = useCallback(() => {
    Object.keys(localStorage).filter((key) => key.startsWith('kl.') && key !== 'kl.lang')
      .forEach((key) => localStorage.removeItem(key))
    Object.keys(sessionStorage).filter((key) => key.startsWith('kl.'))
      .forEach((key) => sessionStorage.removeItem(key))
    localStorage.removeItem('kodulaen.events')
    setAppState('draft')
    setApp({ ...EMPTY_APP })
    setDocs(DOCS.map((doc) => ({ ...doc, status: 'missing' as const, fileName: undefined, feedback: undefined, optional: true })))
    setChosen(null)
    setMessages([])
    navigate('/', { replace: true })
  }, [navigate])

  useEffect(() => {
    const payload: Record<string, unknown> = { screen, state: appState, app, docs, chosen, lang: locale }
    Object.entries(payload).forEach(([key, value]) => localStorage.setItem(`kl.${key}`, JSON.stringify(value)))
  }, [screen, appState, app, docs, chosen, locale])
  useEffect(() => { document.documentElement.lang = locale }, [locale])

  const say = useCallback((agent: AgentId, text: string, delay = 700) => {
    const msgId = ++id.current
    setMessages((current) => [...current, { id: msgId, from: 'agent', agent, text: '', typing: true }])
    setTimeout(() => {
      setMessages((current) => current.map((message) =>
        message.id === msgId ? { ...message, text, typing: false } : message))
    }, delay)
  }, [])
  const ask = useCallback((question: string) => {
    setMessages((current) => [...current, { id: ++id.current, from: 'user', text: question }])
    // Brief follow-ups on the application screen refer to the nearby document
    // discrepancies. Direct the user to explicit, safe controls instead of
    // asking a generic clarification or silently changing financial details.
    const editRequest = /^(?:change|edit|correct|fix|update)(?:\\s+(?:it|this|that|the (?:name|income|details)|my (?:name|income)))?[.!?]*$/i.test(question.trim())
      || /^(?:muuda|paranda)(?:\\s+(?:seda|andmeid|nime|sissetulekut))?[.!?]*$/i.test(question.trim())
    if (screen === 'application' && editRequest) {
      say('document', locale === 'en'
        ? 'Open Documents above. If a name differs, choose "Edit applicant name" and correct your own details. To change income, choose "Edit declared income" or review a suggested amount. Every change requires your confirmation and recalculates the simulated offer.'
        : 'Ava ülal Dokumendid. Kui nimi erineb, vali „Paranda taotleja nime“ ja paranda oma andmed. Sissetuleku muutmiseks vali „Muuda deklareeritud sissetulekut“ või kontrolli soovitatud summat. Muudatus vajab sinu kinnitust ja näidispakkumine arvutatakse uuesti.', 180)
      return
    }
    void askMortgageGuidance(question, locale)
      .then((response) => say('explainer', response, 180))
      .catch(() => say('explainer', locale === 'en' ? answerEnglish(question) : answer(question), 180))
  }, [locale, say, screen])

  useEffect(() => {
    if (screen === 'landing' && introScreen.current !== screen) {
      introScreen.current = screen
      say('intake', locale === 'et' ? 'Tere! Olen sinu Andmete assistent.' : 'Hello! I am your Data Assistant.', 500)
    }
    window.scrollTo({ top: 0 })
  }, [screen, locale, say])

  const back = useCallback(() => {
    const previous: Record<Screen, Screen> = {
      landing: 'landing', intake: 'landing', login: 'intake', application: 'login',
    }
    setScreen(previous[screen])
  }, [screen, setScreen])
  const showBack = screen === 'login' || screen === 'application'
  const set = useCallback((patch: Partial<Application>) => {
    setApp((current) => ({ ...current, ...patch }))
  }, [])
  const requiredDocuments = docs.filter((document) => !document.optional)
  const guestFields = ['kinnisvara_ostu_muugi_hind', 'omafinantseering', 'kinnisvara_tyyp', 'asukoht', 'laenu_tahtaeg_aastates', 'igakuine_netosissetulek', 'praegused_laenumaksed'] as const
  const givenRequirements = guestFields.filter((field) => isKnown(app, field)).length +
    requiredDocuments.filter((document) => document.status === 'verified').length
  const progress = appState === 'submitted' ? 100 : screen === 'landing' ? 0
    : screen === 'intake' ? Math.round(givenRequirements / (guestFields.length + requiredDocuments.length) * 33)
      : screen === 'login' ? 60 : 67

  return {
    app, appState, ask, back, chosen, docs, locale, messages, progress, screen,
    set, setChosen, setDocs, setLocale, setScreen, showBack, agent: SCREEN_AGENT[screen],
    hasJourney, resetJourney, say, setAppState,
  }
}
