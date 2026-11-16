import { useCallback, useEffect, useRef, useState } from 'react'
import type { AgentId, Bank } from '../data'
import type { Locale } from '../i18n'

export type BankStatus = 'sent' | 'processing' | 'offer' | 'declined' | 'timeout'

// Same shape a real SSE / WebSocket backend would push
export type BankEvent = { at: number; bank: Bank; status: BankStatus; agent: AgentId; text: string }

const EVENT_TRANSLATIONS: Record<string, string> = {
  'Luminor võttis taotluse menetlusse.': 'Bank A has started processing the application.',
  'SEB võttis taotluse menetlusse.': 'Bank B has started processing the application.',
  'Swedbank võttis taotluse menetlusse.': 'Bank C has started processing the application.',
  'SEB saatis pakkumise — vaatan üle…': 'Bank B sent an offer — reviewing it…',
  'SEB marginaal on madal (1,49%), aga lepingutasu on teistest kõrgem. Arvestan mõlemat.': 'Bank B has a low margin (1.49%), but its contract fee is higher than the others. I am considering both.',
  'Luminor saatis pakkumise — võrdlen SEB-ga…': 'Bank A sent an offer — comparing it with Bank B…',
  'Luminor on keskel: veidi kõrgem intress, aga väiksemad tasud ja paindlikumad tingimused.': 'Bank A is in the middle: a slightly higher interest rate, but lower fees and more flexible terms.',
  'Swedbank ei ole õigel ajal vastanud. Võid oodata või proovida uuesti – kahe pakkumisega saab juba võrrelda.': 'Bank C did not respond in time. You can wait or try again — two offers are already enough for a comparison.',
  'Saatsin taotluse Swedbank-le uuesti.': 'I sent the application to Bank C again.',
  'Swedbank keeldus pakkumisest.': 'Bank C declined to make an offer.',
  'Swedbank põhjendus: soovitud laenusumma ületab nende sisemist piiri sinu staaži juures. See ei mõjuta teiste pankade pakkumisi.': 'Bank C’s reason: the requested loan amount exceeds its internal limit for your employment history. This does not affect the other banks’ offers.',
}

export function localizeBankEvent(event: BankEvent, locale: Locale): BankEvent {
  return locale === 'en' ? { ...event, text: EVENT_TRANSLATIONS[event.text] ?? event.text } : event
}

type Scripted = Omit<BankEvent, 'at'> & { delay: number }

const SCRIPT: Scripted[] = [
  { delay: 600, bank: 'Luminor', status: 'processing', agent: 'analysis', text: 'Luminor võttis taotluse menetlusse.' },
  { delay: 1400, bank: 'SEB', status: 'processing', agent: 'analysis', text: 'SEB võttis taotluse menetlusse.' },
  { delay: 2200, bank: 'Swedbank', status: 'processing', agent: 'analysis', text: 'Swedbank võttis taotluse menetlusse.' },
  { delay: 4200, bank: 'SEB', status: 'offer', agent: 'analysis', text: 'SEB saatis pakkumise — vaatan üle…' },
  { delay: 5600, bank: 'SEB', status: 'offer', agent: 'explainer', text: 'SEB marginaal on madal (1,49%), aga lepingutasu on teistest kõrgem. Arvestan mõlemat.' },
  { delay: 7600, bank: 'Luminor', status: 'offer', agent: 'analysis', text: 'Luminor saatis pakkumise — võrdlen SEB-ga…' },
  { delay: 9000, bank: 'Luminor', status: 'offer', agent: 'explainer', text: 'Luminor on keskel: veidi kõrgem intress, aga väiksemad tasud ja paindlikumad tingimused.' },
  { delay: 11500, bank: 'Swedbank', status: 'timeout', agent: 'analysis', text: 'Swedbank ei ole õigel ajal vastanud. Võid oodata või proovida uuesti – kahe pakkumisega saab juba võrrelda.' },
]

const RETRY: Scripted[] = [
  { delay: 800, bank: 'Swedbank', status: 'processing', agent: 'analysis', text: 'Saatsin taotluse Swedbank-le uuesti.' },
  { delay: 3200, bank: 'Swedbank', status: 'declined', agent: 'analysis', text: 'Swedbank keeldus pakkumisest.' },
  { delay: 4400, bank: 'Swedbank', status: 'declined', agent: 'explainer', text: 'Swedbank põhjendus: soovitud laenusumma ületab nende sisemist piiri sinu staaži juures. See ei mõjuta teiste pankade pakkumisi.' },
]

const KEY = 'kodulaen.events'

export function useMockEventStream(onEvent: (e: BankEvent) => void) {
  const [events, setEvents] = useState<BankEvent[]>(() => JSON.parse(localStorage.getItem(KEY) || '[]'))
  const timers = useRef<number[]>([])
  const cb = useRef(onEvent)
  cb.current = onEvent

  useEffect(() => {
    localStorage.setItem(KEY, JSON.stringify(events))
  }, [events])
  useEffect(() => () => timers.current.forEach(clearTimeout), [])

  const play = useCallback((script: Scripted[]) => {
    script.forEach(({ delay, ...e }) => {
      timers.current.push(
        window.setTimeout(() => {
          const ev = { ...e, at: Date.now() }
          setEvents((es) => [...es, ev])
          cb.current(ev)
        }, delay),
      )
    })
  }, [])

  const start = useCallback(() => {
    timers.current.forEach(clearTimeout)
    timers.current = []
    setEvents([])
    play(SCRIPT)
  }, [play])

  const retry = useCallback(() => play(RETRY), [play])

  const finishNow = useCallback(() => {
    timers.current.forEach(clearTimeout)
    const now = Date.now()
    setEvents([...SCRIPT, ...RETRY.filter((e) => e.status !== 'processing')].map(({ delay, ...e }, i) => ({ ...e, at: now - 60000 + i * 1000 })))
  }, [])

  const statuses = events.reduce<Record<string, BankStatus>>((s, e) => ({ ...s, [e.bank]: e.status }), {})
  return { events, statuses, start, retry, finishNow }
}
