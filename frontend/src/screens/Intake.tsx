import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowRight, Award, Check, FileText, Loader2, Paperclip, Pencil, Send, Sparkles, UploadCloud } from 'lucide-react'
import { BANKS, DOC_FEEDBACK, answer, type Application, type Bank, type Doc } from '../data'
import { AgentAvatar, Button, Typing, cx } from '../components/ui'
import { calculate, eur, pct, type EuriborState } from '../lib/loan'
import { FIELDS, GROUPS, REQUIRED, birthFromCode, extract, field, isKnown, nextQuestion, type FieldKey } from '../lib/extract'
import { ApiError, REASON_TEXT, SECTION_PATH, api as defaultApi, changedSections, getApiToken, toApiSections, type ApiOffer, type Issue, type MortgageApi, type Recommendation, type Sections, type Simulation, type Status } from '../lib/api'
import type { Locale } from '../i18n'

type Props = {
  app: Application
  locale: Locale
  set: (patch: Partial<Application>) => void
  onDone: () => void
  euribor: EuriborState
  docs: Doc[]
  setDocs: (fn: (d: Doc[]) => Doc[]) => void
  onDocsStage: () => void
  onChoose: (bank: Bank) => void
}

export function useLoanFigures(app: Application, euribor: number) {
  const tulud_kokku = app.igakuine_netosissetulek + (app.muud_sissetulekud_olemas ? app.renditulu + app.sotsiaaltoetused + app.muu_sissetulek : app.muu_sissetulek)
  // Detailed obligations list wins over the quick estimate
  const kohustused_kokku = app.kohustusi_valjaspool_panka && app.kohustused.length ? app.kohustused.reduce((s, k) => s + (k.kuumakse || 0), 0) : app.praegused_laenumaksed
  const c = calculate(
    {
      kinnisvara_maksumus: app.kinnisvara_ostu_muugi_hind,
      sissemakse_summa: app.omafinantseering,
      laenu_tahtaeg_aastates: app.laenu_tahtaeg_aastates,
      laenusaajate_arv: app.kaastaotleja ? 2 : 1,
      netosissetulek_kuus: tulud_kokku,
      praegused_laenukohustused_kuus: kohustused_kokku,
      ulalpeetavate_arv: app.ulalpeetavate_arv,
      kasutaja_intress: app.kasutaja_intress,
    },
    euribor,
  )
  const kuumakse = calculate({ kinnisvara_maksumus: app.laenusumma, sissemakse_summa: 0, laenu_tahtaeg_aastates: app.laenu_tahtaeg_aastates, laenusaajate_arv: 1, netosissetulek_kuus: 1, praegused_laenukohustused_kuus: 0, ulalpeetavate_arv: 0, kasutaja_intress: app.kasutaja_intress }, euribor).kuumakse
  const maksevoime = tulud_kokku - app.leibkonna_kommunaalkulud_yyr - kohustused_kokku
  const ltv = app.kinnisvara_ostu_muugi_hind ? (app.laenusumma / app.kinnisvara_ostu_muugi_hind) * 100 : 0
  return { ...c, tulud_kokku, kohustused_kokku, kuumakse, maksevoime, ltv }
}

type BotMsg = { id: number; from: 'bot'; text: string; typing?: boolean; found?: FieldKey[]; offers?: { list: ApiOffer[]; rec: Recommendation; final?: boolean }; sim?: { result: Simulation; base: number }; action?: 'offers' | 'review' | 'send'; ask?: string }
type Msg = { id: number; from: 'user'; text: string; file?: string } | BotMsg
type ChatState = { msgs: Msg[]; expecting: FieldKey | null }

const CHAT_KEY = 'kl.intakeChat'
const API_KEY = 'kl.apiId'
const EXAMPLE = 'Ostan Tallinnasse 180 000 € korteri, sissemakse 15%, netopalk 2400 €'
const DISCLAIMER = {
  et: 'Pakkumised on simuleeritud ega ole päris finantspakkumised.',
  en: 'Offers are simulations and are not real financial offers.',
} as const

const loadChat = (): ChatState => {
  try {
    const c = JSON.parse(localStorage.getItem(CHAT_KEY) || '') as ChatState
    return Array.isArray(c.msgs) ? c : { msgs: [], expecting: null }
  } catch {
    return { msgs: [], expecting: null }
  }
}

const ISSUE_TEXT: Record<string, string> = {
  DOWN_PAYMENT_TOO_LOW: 'Sissemakse peab olema vähemalt 15% kodu hinnast.',
  DOWN_PAYMENT_EXCEEDS_PRICE: 'Sissemakse ei saa olla suurem kui kodu hind.',
}
const issueText = (i: Issue) => ISSUE_TEXT[i.code] ?? i.message

export function Intake({ app, locale, set, onDone, euribor, docs, setDocs, onDocsStage, onChoose }: Props) {
  const [chat, setChat] = useState<ChatState>(loadChat)
  const [draft, setDraft] = useState('')
  const [status, setStatus] = useState<Status>('Draft')
  const [issues, setIssues] = useState<Issue[]>([])
  const [flash, setFlash] = useState<FieldKey[]>([])
  const [busy, setBusy] = useState(false)
  const id = useRef(Math.max(0, ...chat.msgs.map((m) => m.id)))
  const apiRef = useRef<MortgageApi>(defaultApi)
  const appRef = useRef(app)
  appRef.current = app
  const end = useRef<HTMLDivElement>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const f = useLoanFigures(app, euribor.rate)

  useEffect(() => {
    localStorage.setItem(CHAT_KEY, JSON.stringify({ ...chat, msgs: chat.msgs.filter((m) => !(m.from === 'bot' && m.typing)) }))
  }, [chat])
  useEffect(() => {
    end.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
  }, [chat.msgs.length, busy])

  const known = REQUIRED.filter((r) => isKnown(app, r.key)).length
  const fieldsDone = known === REQUIRED.length && issues.length === 0
  const reqDocs = docs.filter((d) => !d.optional)
  const docsDone = reqDocs.every((d) => d.status === 'verified')
  const nextDoc = reqDocs.find((d) => d.status !== 'verified') ?? docs.find((d) => d.optional && d.status === 'missing')
  const complete = fieldsDone && docsDone

  const say = (m: Omit<BotMsg, 'id' | 'from'>, delay = 650) =>
    new Promise<void>((done) => {
      const mid = ++id.current
      setChat((c) => ({ ...c, msgs: [...c.msgs, { id: mid, from: 'bot', text: '', typing: true }] }))
      setTimeout(() => {
        setChat((c) => ({ ...c, msgs: c.msgs.map((x) => (x.id === mid ? { id: mid, from: 'bot', ...m } : x)) }))
        done()
      }, delay)
    })

  // ---- Backend sync: the Copilot only calls deterministic endpoints ----

  const ensureId = async (a: Application): Promise<string> => {
    const stored = localStorage.getItem(API_KEY)
    if (stored) {
      try {
        await apiRef.current.get(stored)
        return stored
      } catch (error) {
        if (!(error instanceof ApiError) || error.status !== 404) throw error
        localStorage.removeItem(API_KEY)
      }
    }
    let created
    try {
      created = await apiRef.current.create()
    } catch (error) {
      throw error instanceof ApiError ? error : new Error('Backend connection failed.')
    }
    localStorage.setItem(API_KEY, created.id)
    const sections = toApiSections(a)
    for (const k of Object.keys(sections) as (keyof Sections)[]) await apiRef.current.update(created.id, SECTION_PATH[k], sections[k])
    return created.id
  }

  const sync = async (before: Application, after: Application) => {
    const aid = await ensureId(before)
    const sections = toApiSections(after)
    let st: Status | null = null
    for (const k of changedSections(before, after)) st = (await apiRef.current.update(aid, SECTION_PATH[k], sections[k])).status
    if (!st) st = (await apiRef.current.get(aid)).status
    const [missing, iss] = await Promise.all([apiRef.current.missingFields(aid), apiRef.current.validation(aid)])
    setStatus(st)
    setIssues(iss)
    return { aid, missing, issues: iss, status: st }
  }

  // ---- First visit: greet, take name + birth date from Smart-ID ----

  const greeted = useRef(false)
  useEffect(() => {
    // StrictMode runs effects twice in dev – greet only once
    if (greeted.current) return
    greeted.current = true
    if (chat.msgs.length) {
      sync(app, app).catch((error) => {
        void say({
          text: error instanceof ApiError
            ? error.message
            : locale === 'et'
              ? 'Taotluse ühendamine ebaõnnestus. Kontrolli, et backend töötab, ja proovi uuesti.'
              : 'Unable to connect the application. Check that the backend is running and try again.',
        }, 400)
      })
      return
    }
    const patch: Partial<Application> = {}
    const teada = new Set(app.teada ?? [])
    const [fi, ...la] = app.nimi.split(' ')
    if (fi) teada.add('eesnimi')
    if (la.length) teada.add('perenimi')
    const bd = birthFromCode(app.isikukood)
    if (bd) {
      patch.synniaeg = bd
      teada.add('synniaeg')
    }
    const next = { ...app, ...patch, teada: [...teada] }
    set({ ...patch, teada: next.teada })
    sync(app, next).catch((error) => {
      void say({
        text: error instanceof ApiError
          ? error.message
          : locale === 'et'
            ? 'Andmete salvestamine ebaõnnestus. Proovi uuesti.'
            : 'Saving the data failed. Please try again.',
      }, 400)
    })
    say({ text: locale === 'et'
      ? `Tere${fi ? `, ${fi}` : ''}! Räägi oma sõnadega: mis kodu ostad, mis see maksab ja kui palju kuus teenid. Mina panen andmed paremale kirja ja küsin ainult seda, mis on veel puudu.${fi ? '\n\nNime ja sünniaja võtsin Smart-ID-st.' : ''}`
      : `Hello${fi ? `, ${fi}` : ''}! Tell me what home you want to buy, its price, and your monthly income. I will record the details and ask only what is missing.${fi ? '\n\nI received your name and birth date from Smart-ID.' : ''}` }, 500)
    setChat((c) => ({ ...c, expecting: 'kinnisvara_ostu_muugi_hind' }))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const describe = (a: Application, keys: FieldKey[]) => keys.map((k) => `${field(k).label.toLowerCase()} ${field(k).show(a)}`).join(', ')

  const applyAnswer = async (text: string, expecting: FieldKey | null) => {
    const before = appRef.current
    const { patch, found } = extract(text, before, expecting ?? undefined)

    // "Mis siis kui sissemakse oleks 40 000?" → /simulate, stored data untouched
    if (/mis siis kui|kui .{0,30}oleks/i.test(text) && found.length) {
      if (getApiToken()) {
        const aid = await ensureId(before)
        const result = await apiRef.current.simulate(aid, { propertyPrice: patch.kinnisvara_ostu_muugi_hind, downPayment: patch.omafinantseering, loanTermYears: patch.laenu_tahtaeg_aastates })
        await say({ text: `Arvutasin läbi – sinu andmeid ma ei muutnud. Kui ${describe({ ...before, ...patch }, found)}:`, sim: { result, base: f.kuumakse } })
      }
      return
    }

    if (!found.length) {
      if (/\?|^(mis|mida|kuidas|miks)\b/i.test(text.trim())) return say({ text: answer(text) })
      const q = expecting ? field(expecting) : null
      return say({ text: q ? `Ma ei saanud sellest päris aru. ${q.question}` : `Ma ei saanud sellest päris aru. Proovi näiteks: „${EXAMPLE}”` })
    }

    const after: Application = { ...before, ...patch, teada: [...new Set([...(before.teada ?? []), ...found])] }
    set({ ...patch, teada: after.teada })
    setFlash(found)
    setTimeout(() => setFlash([]), 1800)

    const res = await sync(before, after).catch(() => null)
    const parts = [locale === 'et' ? `Sain aru: ${describe(after, found)}.` : `I understood: ${describe(after, found)}.`]
    const c = calculate({ kinnisvara_maksumus: after.kinnisvara_ostu_muugi_hind, sissemakse_summa: after.omafinantseering, laenu_tahtaeg_aastates: after.laenu_tahtaeg_aastates, laenusaajate_arv: after.kaastaotleja ? 2 : 1, netosissetulek_kuus: after.igakuine_netosissetulek + after.muu_sissetulek, praegused_laenukohustused_kuus: after.praegused_laenumaksed, ulalpeetavate_arv: after.ulalpeetavate_arv, kasutaja_intress: null }, euribor.rate)
    if (isKnown(after, 'kinnisvara_ostu_muugi_hind') && isKnown(after, 'omafinantseering') && (found.includes('kinnisvara_ostu_muugi_hind') || found.includes('omafinantseering')))
      parts.push(locale === 'et' ? `Laenusumma tuleb ${eur(after.laenusumma)}, kuumakse umbes ${eur(c.kuumakse)}.` : `The loan amount is ${eur(after.laenusumma)}, with an estimated monthly payment of ${eur(c.kuumakse)}.`)
    if (isKnown(after, 'igakuine_netosissetulek') && after.laenusumma > 0 && after.laenusumma > c.maksimaalne_laenusumma && found.some((k) => ['igakuine_netosissetulek', 'kinnisvara_ostu_muugi_hind', 'omafinantseering', 'praegused_laenumaksed'].includes(k)))
      parts.push(locale === 'et' ? `Ütlen ausalt: sinu sissetuleku juures on realistlik laenusumma kuni ~${eur(c.maksimaalne_laenusumma)}.` : `Based on your income, a realistic loan amount is up to approximately ${eur(c.maksimaalne_laenusumma)}.`)
    res?.issues.forEach((i) => parts.push(issueText(i)))

    const q = nextQuestion(after, res?.missing.length ? res.missing : undefined)
    setChat((c2) => ({ ...c2, expecting: q?.field ?? null }))
    if (REQUIRED.every((r) => isKnown(after, r.key)) && res && !res.issues.length) {
      parts.push(`Kõik ${REQUIRED.length} kohustuslikku andmet on olemas.`)
      const extra = q ? `\n\nKui soovid, täpsusta veel: ${q.text.charAt(0).toLowerCase()}${q.text.slice(1)}` : ''
      await say({ text: `${parts.join(' ')}${extra}\n\nKas arvutan sulle pankade eelpakkumised?`, found, action: 'offers' })
      await askDocs()
      return
    }
    await say({ text: parts.join(' ') + (q ? `\n\n${q.text}` : ''), found })
  }

  // ---- Documents are asked for in the chat, one at a time ----

  const askDocs = async () => {
    const missing = reqDocs.filter((d) => d.status !== 'verified')
    if (!missing.length) return
    onDocsStage()
    const list = missing.map((d) => d.title.toLowerCase()).join(' ja ')
    await say({ text: `Pankade jaoks on vaja veel ${missing.length === 1 ? 'üht dokumenti' : `${missing.length} dokumenti`}: ${list}. Lisa siia esmalt ${missing[0].title.toLowerCase()} (PDF või pilt).`, ask: missing[0].id }, 900)
  }

  const upload = async (file: File, docId = nextDoc?.id) => {
    const doc = docs.find((d) => d.id === docId)
    if (!doc || busy) return
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: doc.title, file: file.name }] }))
    setBusy(true)
    const ok = /\.(pdf|jpe?g|png|asice|bdoc)$/i.test(file.name)
    setDocs((ds) => ds.map((d) => (d.id === doc.id ? { ...d, status: 'checking', fileName: file.name, feedback: undefined } : d)))
    await new Promise((res) => setTimeout(res, 1500))
    const feedback = ok ? DOC_FEEDBACK[doc.id] : 'See fail ei tundu olevat õiget tüüpi. Palun lisa PDF või pilt.'
    const updated = docs.map((d) => (d.id === doc.id ? { ...d, status: ok ? ('verified' as const) : ('invalid' as const), fileName: file.name, feedback } : d))
    setDocs(() => updated)
    const next = updated.find((d) => !d.optional && d.status !== 'verified')
    try {
      if (!ok) await say({ text: feedback, ask: doc.id }, 400)
      else if (next) await say({ text: `${feedback}\n\nNüüd palun ${next.title.toLowerCase()}.`, ask: next.id }, 400)
      else if (!fieldsDone) await say({ text: `${feedback}\n\nDokumendid on olemas – mõned andmed on veel puudu (vaata paremalt).` }, 400)
      else await say({ text: `${feedback}\n\nKõik vajalik on koos! Kui sul on müügi- või broneerimisleping või hindamisakt, võid need lisada kirjaklambriga – see pole kohustuslik.\n\nKui oled valmis, saadan taotluse pankadele ja toon nende pakkumised siia.`, action: 'send' }, 400)
    } finally {
      setBusy(false)
    }
  }

  // ---- Send to banks → real offers arrive in the chat, user decides here ----

  const sendToBanks = async (banks: Bank[]) => {
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: `Saada taotlus: ${banks.join(', ')}` }] }))
    setBusy(true)
    try {
      await say({ text: `Saatsin taotluse ${banks.length === 1 ? 'pangale' : 'pankadele'} ${banks.join(', ')}. Ootan vastuseid…` }, 600)
      const aid = await ensureId(appRef.current)
      const all = await apiRef.current.generateOffers(aid)
      const list = all.filter((o) => banks.includes(o.bankName as Bank))
      for (const o of list) await say({ text: `${o.bankName} vastas: ${pct(o.interestRate, 2)}, kuumakse ${eur(o.monthlyPayment)}.` }, 1100)
      const rec = await apiRef.current.recommendation(aid)
      const best = list.find((o) => o.bankName === rec.bankName) ?? [...list].sort((a, b) => a.totalRepayment - b.totalRepayment)[0]
      setStatus('OffersGenerated')
      const why = best.bankName === rec.bankName ? rec.reasonCodes.map((r) => REASON_TEXT[r] ?? r).join(', ') || 'parim kogutulemus' : 'madalaim kogukulu'
      await say({ text: `Kõik pakkumised on käes. Minu soovitus on ${best.bankName} – ${why}. Otsus on sinu: vali pank, kellega jätkata.`, offers: { list, rec: { ...rec, bankName: best.bankName }, final: true } }, 900)
    } catch {
      await say({ text: 'Saatmine ebaõnnestus. Proovi uuesti.', action: 'send' })
    } finally {
      setBusy(false)
    }
  }

  const send = async (text: string, expecting = chat.expecting) => {
    const t = text.trim()
    if (!t || busy) return
    setDraft('')
    setChat((c) => ({ ...c, msgs: [...c.msgs, { id: ++id.current, from: 'user', text: t }] }))
    setBusy(true)
    try {
      await applyAnswer(t, expecting)
    } finally {
      setBusy(false)
    }
  }

  const genOffers = async () => {
    setBusy(true)
    try {
      const aid = await ensureId(app)
      const list = await apiRef.current.generateOffers(aid)
      const rec = await apiRef.current.recommendation(aid)
      setStatus('OffersGenerated')
      const why = rec.reasonCodes.map((r) => REASON_TEXT[r] ?? r).join(', ') || 'parim kogutulemus'
      await say({ text: `Arvutasin ${list.length} panga eelpakkumised. Soovitan ${rec.bankName} – ${why}. Hindasin intressi (40%), kuumakset (30%) ja kogu tagasimakset (30%).\n\nPäris pakkumised teevad pangad pärast dokumente.`, offers: { list, rec } }, 900)
    } catch (e) {
      await say({ text: e instanceof ApiError && e.issues.length ? e.issues.map(issueText).join(' ') : 'Pakkumiste arvutamine ebaõnnestus. Proovi uuesti.' })
    } finally {
      setBusy(false)
    }
  }

  const lastBot = [...chat.msgs].reverse().find((m): m is BotMsg => m.from === 'bot')
  const chips = !busy && lastBot && !lastBot.typing && chat.expecting ? (chat.msgs.length <= 1 ? [EXAMPLE] : field(chat.expecting).chips) : undefined

  return (
    <div className="mx-auto grid max-w-6xl gap-6 px-4 py-6 pb-32 sm:px-8 lg:grid-cols-[minmax(0,1fr)_380px] lg:py-8 lg:pb-12">
      {/* Mobile progress */}
      <div className="sticky top-16 z-10 -mx-4 flex items-center gap-3 border-b border-line bg-canvas/95 px-4 py-3 backdrop-blur lg:hidden">
        <Ring value={known} total={REQUIRED.length} size={36} />
        <span className="text-sm">
          <b>{known}/{REQUIRED.length}</b> kohustuslikku teada
        </span>
        {complete && (
          <Button className="ml-auto px-4! py-2! text-sm" onClick={onDone}>
            Edasi <ArrowRight size={16} />
          </Button>
        )}
      </div>

      {/* Chat */}
      <section className="flex min-h-[70vh] flex-col overflow-hidden rounded-3xl border border-line bg-white lg:h-[calc(100vh-8rem)] lg:min-h-0">
        <header className="flex items-center gap-3 border-b border-line px-5 py-4">
          <AgentAvatar id="intake" size={40} />
          <div>
            <p className="font-semibold">Nutikas kodulaenu teekond</p>
            <p className="text-sm text-muted">Kirjuta vabalt – panen andmed ise kirja</p>
          </div>
          <span className="ml-auto hidden items-center gap-1.5 rounded-full bg-canvas px-3 py-1 text-xs text-muted sm:flex">
          </span>
        </header>

        <div className="flex-1 space-y-5 overflow-y-auto px-5 py-6" aria-live="polite">
          {chat.msgs.map((m) =>
            m.from === 'user' ? (
              <div key={m.id} className="fade-up flex justify-end">
                {m.file ? (
                  <p className="flex max-w-[80%] items-center gap-3 rounded-2xl rounded-br-md bg-ink px-4 py-3 text-white">
                    <FileText size={20} className="shrink-0 opacity-70" />
                    <span className="min-w-0">
                      <span className="block truncate font-medium">{m.file}</span>
                      <span className="block text-xs text-white/60">{m.text}</span>
                    </span>
                  </p>
                ) : (
                  <p className="max-w-[80%] whitespace-pre-line rounded-2xl rounded-br-md bg-ink px-4 py-3 leading-relaxed text-white">{m.text}</p>
                )}
              </div>
            ) : (
              <div key={m.id} className="fade-up flex gap-3">
                <AgentAvatar id="intake" size={32} />
                <div className="min-w-0 max-w-[88%] space-y-3">
                  <div className="whitespace-pre-line rounded-2xl rounded-tl-md bg-canvas px-4 py-3 leading-relaxed">{m.typing ? <Typing /> : m.text}</div>
                  {!!m.found?.length && (
                    <div className="flex flex-wrap gap-1.5">
                      {m.found.map((k) => (
                        <span key={k} className="inline-flex items-center gap-1 rounded-full border border-accent/30 bg-accent-soft px-2.5 py-0.5 text-xs font-medium text-accent-deep">
                          <Check size={12} strokeWidth={3} /> {field(k).label}
                        </span>
                      ))}
                    </div>
                  )}
                  {m.sim && <SimCard {...m.sim} />}
                  {m.offers && <OffersCard {...m.offers} onChoose={m.offers.final ? onChoose : undefined} />}
                  {m.action === 'send' && complete && m.id === lastBot?.id && !busy && <SendCard onSend={sendToBanks} onReview={onDone} />}
                  {m.action === 'offers' && status === 'ReadyForOffers' && m.id === lastBot?.id && (
                    <Button variant="soft" disabled={busy} onClick={genOffers}>
                      <Sparkles size={17} /> Arvuta eelpakkumised
                    </Button>
                  )}
                  {m.ask && m.id === lastBot?.id && !busy && docs.find((d) => d.id === m.ask)?.status !== 'verified' && <DropZone doc={docs.find((d) => d.id === m.ask)!} onFile={(f) => upload(f, m.ask)} />}
                  {m.action === 'review' && complete && m.id === lastBot?.id && (
                    <Button disabled={busy} onClick={onDone}>
                      Vaata taotlus üle <ArrowRight size={17} />
                    </Button>
                  )}
                </div>
              </div>
            ),
          )}
          {busy && !lastBot?.typing && (
            <div className="flex gap-3">
              <AgentAvatar id="intake" size={32} />
              <div className="rounded-2xl rounded-tl-md bg-canvas px-4 py-3"><Typing /></div>
            </div>
          )}
          <div ref={end} />
        </div>

        {chips && chips.length > 0 && (
          <div className="flex flex-wrap gap-2 px-5 pb-3">
            {chips.map((c) => (
              <button key={c} onClick={() => send(c)} className="rounded-full border border-line bg-white px-3.5 py-1.5 text-sm transition hover:border-accent hover:bg-accent-soft hover:text-accent-deep">
                {c}
              </button>
            ))}
          </div>
        )}
        <form
          onSubmit={(e) => {
            e.preventDefault()
            send(draft)
          }}
          className="flex items-center gap-2 border-t border-line p-3"
        >
          <input
            ref={fileInput}
            type="file"
            accept=".pdf,.jpg,.jpeg,.png,.asice,.bdoc"
            className="hidden"
            onChange={(e) => {
              const file = e.target.files?.[0]
              if (file) upload(file)
              e.target.value = ''
            }}
          />
          <button type="button" disabled={busy || !nextDoc} onClick={() => fileInput.current?.click()} className="grid size-12 shrink-0 place-items-center rounded-full text-muted transition hover:bg-canvas hover:text-ink disabled:opacity-40" aria-label={nextDoc ? `Lisa ${nextDoc.title}` : 'Lisa fail'} title={nextDoc ? `Lisa: ${nextDoc.title}` : 'Kõik dokumendid on lisatud'}>
            <Paperclip size={19} />
          </button>
          <input value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Kirjuta oma sõnadega…" className="min-w-0 flex-1 rounded-full bg-canvas px-5 py-3.5 outline-none focus:ring-4 focus:ring-accent/15" aria-label="Sõnum assistendile" />
          <button type="submit" disabled={!draft.trim() || busy} className="grid size-12 place-items-center rounded-full bg-accent text-white transition hover:bg-accent-deep disabled:opacity-40" aria-label="Saada">
            <Send size={18} />
          </button>
        </form>
      </section>

      {/* What we know */}
      <aside className="space-y-4 lg:sticky lg:top-24 lg:h-[calc(100vh-8rem)] lg:overflow-y-auto">
        <div className="rounded-3xl border border-line bg-white p-5">
          <div className="flex items-center gap-4">
            <Ring value={known} total={REQUIRED.length} size={56} />
            <div>
              <p className="font-display text-xl">Mida me juba teame</p>
              <p className="text-sm text-muted">
                {known}/{REQUIRED.length} kohustuslikku · {status === 'Draft' ? 'kogume andmeid' : status === 'ReadyForOffers' ? 'valmis pakkumisteks' : 'pakkumised arvutatud'}
              </p>
            </div>
          </div>
          {isKnown(app, 'kinnisvara_ostu_muugi_hind') && isKnown(app, 'omafinantseering') && (
            <div className="fade-up mt-4 grid grid-cols-2 gap-px overflow-hidden rounded-2xl bg-line">
              <Mini k={locale === 'et' ? 'Laenusumma' : 'Loan amount'} v={eur(app.laenusumma)} />
              <Mini k={locale === 'et' ? 'Kuumakse ~' : 'Monthly payment ~'} v={eur(f.kuumakse)} />
              <Mini k="Max laen" v={isKnown(app, 'igakuine_netosissetulek') ? eur(f.maksimaalne_laenusumma) : '—'} warn={isKnown(app, 'igakuine_netosissetulek') && app.laenusumma > f.maksimaalne_laenusumma} />
              <Mini k="Intress" v={pct(f.efektiivne_intress, 2)} />
            </div>
          )}
        </div>

        {GROUPS.map((g) => (
          <div key={g} className="rounded-3xl border border-line bg-white p-5">
            <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-muted">{g}</p>
            <ul className="divide-y divide-line">
              {FIELDS.filter((x) => x.group === g).map((x) => (
                <KnownRow
                  key={x.key}
                  label={x.label}
                  value={isKnown(app, x.key) ? x.show(app) : null}
                  required={x.required}
                  flash={flash.includes(x.key)}
                  issue={issues.find((i) => i.field.toLowerCase().endsWith(x.api.toLowerCase()))}
                  onEdit={(v) => send(v, x.key)}
                />
              ))}
            </ul>
          </div>
        ))}

        <div className="rounded-3xl border border-line bg-white p-5">
          <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-muted">Dokumendid</p>
          <ul className="divide-y divide-line">
            {docs.map((d) => (
              <li key={d.id} className="flex items-center gap-2 py-2.5">
                <span className={cx('grid size-5 shrink-0 place-items-center rounded-full', d.status === 'verified' ? 'bg-accent text-white' : d.status === 'invalid' ? 'bg-bad text-white' : 'border border-dashed border-[#c9c3b5]')}>
                  {d.status === 'verified' && <Check size={12} strokeWidth={3} />}
                  {d.status === 'checking' && <Loader2 size={12} className="animate-spin text-muted" />}
                </span>
                <span className="min-w-0 text-sm text-muted">{d.title}</span>
                <span className={cx('ml-auto shrink-0 text-right text-sm', d.status === 'verified' ? 'max-w-32 truncate font-semibold' : d.status === 'invalid' ? 'text-bad' : 'text-[#a39d90]')}>
                  {d.status === 'verified' ? d.fileName : d.status === 'checking' ? 'kontrollin…' : d.status === 'invalid' ? 'ei sobi' : d.optional ? 'valikuline' : 'puudu'}
                </span>
              </li>
            ))}
          </ul>
          {!fieldsDone && !docsDone && <p className="mt-2 text-xs text-muted">Küsin dokumente, kui andmed on koos. Võid need ka kohe kirjaklambriga lisada.</p>}
        </div>

        <Button className="w-full" disabled={!complete} onClick={onDone}>
          Vaata taotlus üle <ArrowRight size={18} />
        </Button>
        <p className="px-2 text-center text-xs text-muted">{DISCLAIMER[locale]}</p>
      </aside>
    </div>
  )
}

function DropZone({ doc, onFile }: { doc: Doc; onFile: (f: File) => void }) {
  const [drag, setDrag] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  return (
    <>
    <button
      type="button"
      onClick={() => input.current?.click()}
      onDragOver={(e) => (e.preventDefault(), setDrag(true))}
      onDragLeave={() => setDrag(false)}
      onDrop={(e) => {
        e.preventDefault()
        setDrag(false)
        const f = e.dataTransfer.files[0]
        if (f) onFile(f)
      }}
      className={cx('fade-up flex w-full items-center gap-4 rounded-2xl border-2 border-dashed px-5 py-4 text-left transition', drag ? 'border-accent bg-accent-soft' : 'border-line bg-white hover:border-accent/60')}
    >
      <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-accent-soft text-accent-deep">
        <UploadCloud size={20} />
      </span>
      <span>
        <span className="block font-semibold">{doc.title}</span>
        <span className="block text-sm text-muted">Lohista fail siia või vali arvutist · PDF, JPG, PNG</span>
      </span>
    </button>
    <input ref={input} type="file" accept=".pdf,.jpg,.jpeg,.png,.asice,.bdoc" className="hidden" onChange={(e) => e.target.files?.[0] && onFile(e.target.files[0])} />
    </>
  )
}

function KnownRow({ label, value, required, flash, issue, onEdit }: { label: string; value: string | null; required: boolean; flash: boolean; issue?: Issue; onEdit: (v: string) => void }) {
  const [editing, setEditing] = useState(false)
  const [v, setV] = useState('')
  return (
    <li className={cx('-mx-2 rounded-xl px-2 py-2.5 transition-colors duration-700', flash && 'bg-accent-soft')}>
      {editing ? (
        <form
          onSubmit={(e) => {
            e.preventDefault()
            if (v.trim()) onEdit(v)
            setEditing(false)
          }}
          className="flex items-center gap-2"
        >
          <span className="w-28 shrink-0 text-sm text-muted">{label}</span>
          <input autoFocus value={v} onChange={(e) => setV(e.target.value)} onBlur={() => setEditing(false)} className="min-w-0 flex-1 rounded-lg border border-accent bg-white px-2 py-1 text-sm outline-none ring-4 ring-accent/15" />
        </form>
      ) : (
        <button onClick={() => (setV(''), setEditing(true))} className="group flex w-full items-center gap-2 text-left" title="Muuda">
          <span className={cx('grid size-5 shrink-0 place-items-center rounded-full', value ? 'bg-accent text-white' : 'border border-dashed border-[#c9c3b5]')}>{value && <Check size={12} strokeWidth={3} />}</span>
          <span className="text-sm text-muted">{label}</span>
          {value ? <span className={cx('ml-auto truncate text-right text-sm font-semibold tabular-nums', flash && 'fade-up')}>{value}</span> : <span className="ml-auto text-sm text-[#a39d90]">{required ? 'puudu' : 'valikuline'}</span>}
          <Pencil size={13} className="shrink-0 text-muted opacity-0 transition group-hover:opacity-100" />
        </button>
      )}
      {issue && <p className="mt-1 pl-7 text-xs text-warn">{issueText(issue)}</p>}
    </li>
  )
}

function Ring({ value, total, size }: { value: number; total: number; size: number }) {
  const r = size / 2 - 4
  const c = 2 * Math.PI * r
  return (
    <span className="relative grid shrink-0 place-items-center" style={{ width: size, height: size }}>
      <svg width={size} height={size} className="-rotate-90">
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="var(--color-line)" strokeWidth={4} />
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="var(--color-accent)" strokeWidth={4} strokeLinecap="round" strokeDasharray={c} strokeDashoffset={c * (1 - value / total)} className="transition-[stroke-dashoffset] duration-700" />
      </svg>
      {size > 40 && <span className="absolute text-sm font-semibold tabular-nums">{Math.round((value / total) * 100)}%</span>}
    </span>
  )
}

const Mini = ({ k, v, warn }: { k: string; v: string; warn?: boolean }) => (
  <div className="bg-canvas px-3 py-2.5">
    <p className="text-xs text-muted">{k}</p>
    <p className={cx('font-semibold tabular-nums', warn && 'text-warn')}>{v}</p>
  </div>
)

function SendCard({ onSend, onReview }: { onSend: (b: Bank[]) => void; onReview: () => void }) {
  const [banks, setBanks] = useState<Bank[]>([...BANKS])
  const [agree, setAgree] = useState(false)
  return (
    <div className="fade-up space-y-4 rounded-2xl border border-line bg-white p-4">
      <div className="flex flex-wrap gap-2">
        {BANKS.map((b) => {
          const on = banks.includes(b)
          return (
            <label key={b} className={cx('flex cursor-pointer items-center gap-2 rounded-full border px-3 py-1.5 text-sm transition', on ? 'border-accent bg-accent-soft text-accent-deep' : 'border-line text-muted')}>
              <input type="checkbox" className="size-4 accent-[#2f6b5e]" checked={on} onChange={() => setBanks(on ? banks.filter((x) => x !== b) : [...banks, b])} />
              {b}
            </label>
          )
        })}
      </div>
      <label className="flex items-start gap-2.5 text-sm">
        <input type="checkbox" className="mt-0.5 size-4 accent-[#2f6b5e]" checked={agree} onChange={(e) => setAgree(e.target.checked)} />
        <span>Kinnitan, et andmed on õiged, ja annan nõusoleku nende edastamiseks valitud pankadele.</span>
      </label>
      <div className="flex flex-wrap items-center gap-3">
        <Button disabled={!agree || !banks.length} onClick={() => onSend(banks)}>
          <Send size={16} /> {locale === 'et' ? 'Saada pankadele' : 'Send to banks'}
        </Button>
        <button onClick={onReview} className="text-sm text-accent-deep underline-offset-4 hover:underline">
          Vaata enne andmed üle
        </button>
      </div>
    </div>
  )
}

function explainOffer(o: ApiOffer, list: ApiOffer[], recommended: boolean) {
  const others = list.filter((x) => x !== o)
  const minRate = Math.min(...list.map((x) => x.interestRate))
  const minMonthly = Math.min(...list.map((x) => x.monthlyPayment))
  const minTotal = Math.min(...list.map((x) => x.totalRepayment))
  const good: string[] = []
  const bad: string[] = []
  if (o.interestRate === minRate) good.push(`Madalaim intress (${pct(o.interestRate, 2)}) – iga kuu läheb vähem raha intressiks.`)
  else bad.push(`Intress on ${pct(o.interestRate - minRate, 2)} kõrgem kui parimal pakkumisel.`)
  if (o.monthlyPayment === minMonthly) good.push(`Väikseim kuumakse – ${eur(o.monthlyPayment)} jätab eelarvesse kõige rohkem ruumi.`)
  else bad.push(`Kuumakse on ${eur(o.monthlyPayment - minMonthly)} võrra suurem kui odavaimal.`)
  if (o.totalRepayment === minTotal) good.push(`Kogu laenuperioodi peale maksad kõige vähem tagasi: ${eur(o.totalRepayment)}.`)
  else bad.push(`${o.loanTermYears} aasta jooksul maksad ${eur(o.totalRepayment - minTotal)} rohkem tagasi.`)
  if (!others.length) good.push('Ainus saabunud pakkumine, nii et võrdlust teistega pole.')
  const summary = recommended ? 'Soovitan seda, sest kokkuvõttes (intress 40%, kuumakse 30%, kogukulu 30%) on see kõige soodsam.' : bad.length > good.length ? 'Selle pakkumisega maksaksid sama laenu eest rohkem.' : 'Hea pakkumine, aga soovitatust veidi kallim.'
  return { good, bad, summary }
}

function OffersCard({ list, rec, onChoose }: { list: ApiOffer[]; rec: Recommendation; final?: boolean; onChoose?: (b: Bank) => void }) {
  const sorted = useMemo(() => [...list].sort((a, b) => (a.bankName === rec.bankName ? -1 : b.bankName === rec.bankName ? 1 : a.monthlyPayment - b.monthlyPayment)), [list, rec])
  const [open, setOpen] = useState<string | null>(null)
  const openOffer = sorted.find((o) => o.bankName === open)
  const ex = openOffer && explainOffer(openOffer, list, openOffer.bankName === rec.bankName)
  return (
    <div className="space-y-3 font-sans">
      <div className="grid gap-3 sm:grid-cols-3">
        {sorted.map((o) => {
          const top = o.bankName === rec.bankName
          return (
            <div key={o.bankName} className={cx('flex flex-col rounded-2xl border p-4', top ? 'border-accent bg-accent-soft/50' : 'border-line bg-white', open === o.bankName && 'ring-4 ring-accent/15')}>
              <div className="flex items-center gap-2">
                <span className="grid size-8 place-items-center rounded-lg bg-ink text-sm font-semibold text-white">{o.bankName.slice(-1)}</span>
                <span className="font-semibold">{o.bankName}</span>
              </div>
              <div className="mt-2 h-6">
                {top && (
                  <span className="inline-flex items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-xs font-semibold text-white">
                    <Award size={12} /> Soovitatud
                  </span>
                )}
              </div>
              <p className="mt-1 text-2xl font-semibold tabular-nums">{eur(o.monthlyPayment)}</p>
              <p className="text-sm text-muted">kuus</p>
              <dl className="mt-3 space-y-1 border-t border-line pt-3 text-sm">
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">Intress</dt>
                  <dd className="font-semibold tabular-nums">{pct(o.interestRate, 2)}</dd>
                </div>
                <div className="flex justify-between gap-2">
                  <dt className="text-muted">Kokku</dt>
                  <dd className="font-semibold tabular-nums">{eur(o.totalRepayment)}</dd>
                </div>
              </dl>
              <div className="mt-4 flex flex-col gap-2">
                <button onClick={() => setOpen(open === o.bankName ? null : o.bankName)} className="inline-flex items-center justify-center gap-1.5 rounded-full border border-line bg-white px-3 py-1.5 text-sm font-semibold text-accent-deep transition hover:border-accent" aria-expanded={open === o.bankName}>
                  <Sparkles size={14} /> {open === o.bankName ? 'Peida selgitus' : 'Miks?'}
                </button>
                {onChoose && (
                  <Button variant={top ? 'primary' : 'soft'} className="py-2! text-sm" onClick={() => onChoose(o.bankName as Bank)}>
                    Vali {o.bankName}
                  </Button>
                )}
              </div>
            </div>
          )
        })}
      </div>
      {openOffer && ex && (
        <div className="fade-up rounded-2xl border border-line bg-white p-4 text-sm">
          <p className="font-semibold">Miks {openOffer.bankName}?</p>
          <p className="mt-1 text-muted">{ex.summary}</p>
          <ul className="mt-3 space-y-1.5">
            {ex.good.map((g) => (
              <li key={g} className="flex gap-2"><Check size={16} className="mt-0.5 shrink-0 text-accent" strokeWidth={3} />{g}</li>
            ))}
            {ex.bad.map((g) => (
              <li key={g} className="flex gap-2"><span className="mt-0.5 grid size-4 shrink-0 place-items-center rounded-full bg-warn/15 text-xs font-bold text-warn">!</span>{g}</li>
            ))}
          </ul>
        </div>
      )}
      <p className="text-xs text-muted">{DISCLAIMER[locale]}</p>
    </div>
  )
}

function SimCard({ result, base }: { result: Simulation; base: number }) {
  const best = Math.min(...result.offers.map((o) => o.monthlyPayment))
  const diff = base ? best - base : 0
  return (
    <div className="rounded-2xl border border-dashed border-accent/50 px-4 py-3">
      <p className="text-xs font-semibold uppercase tracking-wider text-accent-deep">Mis siis kui</p>
      <div className="mt-2 flex flex-wrap items-baseline gap-x-6 gap-y-1">
        <span>
          <span className="text-sm text-muted">Laen </span>
          <b className="tabular-nums">{eur(result.loanAmount)}</b>
        </span>
        <span>
          <span className="text-sm text-muted">Parim kuumakse </span>
          <b className="tabular-nums">{eur(best)}</b>
        </span>
        {!!base && (
          <span className={cx('text-sm font-medium', diff <= 0 ? 'text-accent-deep' : 'text-warn')}>
            {diff <= 0 ? '−' : '+'}
            {eur(Math.abs(diff))} praegusega võrreldes
          </span>
        )}
      </div>
    </div>
  )
}
