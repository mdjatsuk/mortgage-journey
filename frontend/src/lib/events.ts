import { useCallback, useEffect, useRef, useState } from 'react'
import type { AgentId, Bank } from '../data'

export type BankStatus = 'sent' | 'processing' | 'offer' | 'declined' | 'timeout'

// Same shape a real SSE / WebSocket backend would push
export type BankEvent = { at: number; bank: Bank; status: BankStatus; agent: AgentId; text: string }

type Scripted = Omit<BankEvent, 'at'> & { delay: number }

const SCRIPT: Scripted[] = [
  { delay: 600, bank: 'Pank A', status: 'processing', agent: 'analysis', text: 'Pank A võttis taotluse menetlusse.' },
  { delay: 1400, bank: 'Pank B', status: 'processing', agent: 'analysis', text: 'Pank B võttis taotluse menetlusse.' },
  { delay: 2200, bank: 'Pank C', status: 'processing', agent: 'analysis', text: 'Pank C võttis taotluse menetlusse.' },
  { delay: 4200, bank: 'Pank B', status: 'offer', agent: 'analysis', text: 'Pank B saatis pakkumise — vaatan üle…' },
  { delay: 5600, bank: 'Pank B', status: 'offer', agent: 'explainer', text: 'Pank B marginaal on madal (1,49%), aga lepingutasu on teistest kõrgem. Arvestan mõlemat.' },
  { delay: 7600, bank: 'Pank A', status: 'offer', agent: 'analysis', text: 'Pank A saatis pakkumise — võrdlen Pank B-ga…' },
  { delay: 9000, bank: 'Pank A', status: 'offer', agent: 'explainer', text: 'Pank A on keskel: veidi kõrgem intress, aga väiksemad tasud ja paindlikumad tingimused.' },
  { delay: 11500, bank: 'Pank C', status: 'timeout', agent: 'analysis', text: 'Pank C ei ole õigel ajal vastanud. Võid oodata või proovida uuesti – kahe pakkumisega saab juba võrrelda.' },
]

const RETRY: Scripted[] = [
  { delay: 800, bank: 'Pank C', status: 'processing', agent: 'analysis', text: 'Saatsin taotluse Pank C-le uuesti.' },
  { delay: 3200, bank: 'Pank C', status: 'declined', agent: 'analysis', text: 'Pank C keeldus pakkumisest.' },
  { delay: 4400, bank: 'Pank C', status: 'declined', agent: 'explainer', text: 'Pank C põhjendus: soovitud laenusumma ületab nende sisemist piiri sinu staaži juures. See ei mõjuta teiste pankade pakkumisi.' },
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

  // Demo helper: jump straight to the end state without waiting
  const finishNow = useCallback(() => {
    timers.current.forEach(clearTimeout)
    const now = Date.now()
    setEvents([...SCRIPT, ...RETRY.filter((e) => e.status !== 'processing')].map(({ delay, ...e }, i) => ({ ...e, at: now - 60000 + i * 1000 })))
  }, [])

  const statuses = events.reduce<Record<string, BankStatus>>((s, e) => ({ ...s, [e.bank]: e.status }), {})
  return { events, statuses, start, retry, finishNow }
}
