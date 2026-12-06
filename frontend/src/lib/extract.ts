// Deterministic fallback used only when the structured Copilot service is unavailable.
import { ENUMS, type Application } from '../data'
import { eur } from './loan'

export type FieldKey =
  | 'eesnimi' | 'perenimi' | 'synniaeg' | 'email' | 'telefon' | 'perekonnaseis' | 'ulalpeetavate_arv'
  | 'toosuhe' | 'igakuine_netosissetulek' | 'muu_sissetulek'
  | 'praegused_laenumaksed' | 'krediitkaardi_limiidid'
  | 'kinnisvara_tyyp' | 'asukoht' | 'kinnisvara_ostu_muugi_hind' | 'omafinantseering' | 'laenu_tahtaeg_aastates'
  | 'kaastaotleja'

export type Group = 'Isiklik' | 'Töö ja sissetulek' | 'Kohustused' | 'Vara ja laen'
export const GROUPS: Group[] = ['Vara ja laen', 'Töö ja sissetulek', 'Kohustused', 'Isiklik']

export const TOOSUHE = ['Tähtajatu tööleping', 'Tähtajaline tööleping', 'FIE', 'Ettevõtja', 'Muu'] as const
export const KINNISVARA = ['Korter', 'Maja', 'Ridaelamu', 'Krunt'] as const

type Field = {
  key: FieldKey
  label: string
  group: Group
  required: boolean
  api: string // backend field name (missing-fields uses these)
  question: string
  chips?: readonly string[]
  show: (a: Application) => string
}

const money = (n: number) => eur(n)
const first = (a: Application) => a.nimi.split(' ')[0] ?? ''
const last = (a: Application) => a.nimi.split(' ').slice(1).join(' ')

// Order = the order the Copilot asks in
export const FIELDS: Field[] = [
  { key: 'kinnisvara_ostu_muugi_hind', label: 'Kodu hind', group: 'Vara ja laen', required: true, api: 'propertyPrice', question: 'Mis kodu sa ostad ja mis on selle hind?', show: (a) => money(a.kinnisvara_ostu_muugi_hind) },
  { key: 'omafinantseering', label: 'Sissemakse', group: 'Vara ja laen', required: true, api: 'downPayment', question: 'Kui suur on sinu sissemakse? Võid öelda eurodes või protsendina, nt „15%”.', chips: ['15%', '20%', '25%'], show: (a) => money(a.omafinantseering) },
  { key: 'kinnisvara_tyyp', label: 'Vara tüüp', group: 'Vara ja laen', required: true, api: 'propertyType', question: 'Kas see on korter, maja, ridaelamu või krunt?', chips: KINNISVARA, show: (a) => a.kinnisvara_tyyp },
  { key: 'asukoht', label: 'Asukoht', group: 'Vara ja laen', required: true, api: 'location', question: 'Mis linnas või vallas kodu asub?', chips: ['Tallinn', 'Tartu', 'Pärnu'], show: (a) => a.asukoht },
  { key: 'laenu_tahtaeg_aastates', label: 'Periood', group: 'Vara ja laen', required: false, api: 'loanTermYears', question: 'Mitmeks aastaks soovid laenu võtta? Kõige levinum on 30 aastat.', chips: ['20 aastat', '25 aastat', '30 aastat'], show: (a) => `${a.laenu_tahtaeg_aastates} aastat` },
  { key: 'igakuine_netosissetulek', label: 'Netosissetulek', group: 'Töö ja sissetulek', required: true, api: 'monthlyNetIncome', question: 'Kui palju sa kuus kätte saad (netopalk)?', show: (a) => `${money(a.igakuine_netosissetulek)} / kuu` },
  { key: 'toosuhe', label: 'Töösuhe', group: 'Töö ja sissetulek', required: true, api: 'employmentType', question: 'Mis vormis sa töötad?', chips: TOOSUHE, show: (a) => a.toosuhe },
  { key: 'muu_sissetulek', label: 'Muu sissetulek', group: 'Töö ja sissetulek', required: false, api: 'otherMonthlyIncome', question: 'Kas sul on muud regulaarset tulu, nt renditulu?', chips: ['Muud tulu pole'], show: (a) => (a.muu_sissetulek ? `${money(a.muu_sissetulek)} / kuu` : 'Puudub') },
  { key: 'praegused_laenumaksed', label: 'Laenumaksed', group: 'Kohustused', required: true, api: 'existingLoanPayments', question: 'Kas sul on praegu laene, liisingut või järelmaksu? Kui jah, siis kui suur on kuumakse kokku?', chips: ['Laene pole'], show: (a) => (a.praegused_laenumaksed ? `${money(a.praegused_laenumaksed)} / kuu` : 'Puuduvad') },
  { key: 'krediitkaardi_limiidid', label: 'Krediitkaardi limiit', group: 'Kohustused', required: false, api: 'creditCardLimits', question: 'Kas sul on krediitkaarti? Pangad arvestavad ka limiiti.', chips: ['Krediitkaarti pole'], show: (a) => (a.krediitkaardi_limiidid ? money(a.krediitkaardi_limiidid) : 'Puudub') },
  { key: 'eesnimi', label: 'Eesnimi', group: 'Isiklik', required: true, api: 'firstName', question: 'Mis on sinu eesnimi?', show: first },
  { key: 'perenimi', label: 'Perekonnanimi', group: 'Isiklik', required: true, api: 'lastName', question: 'Mis on sinu perekonnanimi?', show: last },
  { key: 'synniaeg', label: 'Sünniaeg', group: 'Isiklik', required: true, api: 'birthDate', question: 'Mis on sinu sünniaeg (pp.kk.aaaa)?', show: (a) => a.synniaeg.split('-').reverse().join('.') },
  { key: 'perekonnaseis', label: 'Perekonnaseis', group: 'Isiklik', required: true, api: 'maritalStatus', question: 'Mis on sinu perekonnaseis?', chips: ENUMS.perekonnaseis, show: (a) => a.perekonnaseis },
  { key: 'ulalpeetavate_arv', label: 'Ülalpeetavad', group: 'Isiklik', required: false, api: 'dependants', question: 'Kas sul on lapsi või teisi ülalpeetavaid?', chips: ['Pole', '1', '2', '3'], show: (a) => String(a.ulalpeetavate_arv) },
  { key: 'kaastaotleja', label: 'Kaastaotleja', group: 'Isiklik', required: false, api: 'coApplicant', question: 'Kas taotlete koos teise inimesega?', show: (a) => a.kaastaotleja ? 'Jah' : 'Ei' },
  { key: 'telefon', label: 'Telefon', group: 'Isiklik', required: true, api: 'phone', question: 'Viimaseks kontaktid: mis on sinu telefoninumber ja e-post?', show: (a) => a.telefon },
  { key: 'email', label: 'E-post', group: 'Isiklik', required: true, api: 'email', question: 'Mis on sinu e-posti aadress?', show: (a) => a.email },
]
export const REQUIRED = FIELDS.filter((f) => f.required)
export const field = (k: FieldKey) => FIELDS.find((f) => f.key === k)!
export const isKnown = (a: Application, k: FieldKey) => (a.teada ?? []).includes(k)

// ---------- parsing helpers ----------

// Recognize common Estonian/English misspellings in mortgage vocabulary.
// Limit fuzzy corrections to long domain words to avoid changing names or locations.
const mortgageWords = [
  'sissetulek', 'netosissetulek', 'netopalk', 'sissemakse', 'omafinantseering',
  'laenumaksed', 'laenumakse', 'laene', 'laenud', 'laenu', 'korter',
  'tallinn', 'palk', 'säästud', 'periood', 'aastat', 'hind', 'maksab',
  'income', 'salary', 'deposit', 'payment', 'mortgage', 'apartment',
]
function editDistance(a: string, b: string): number {
  let prev = Array.from({ length: b.length + 1 }, (_, j) => j)
  for (let i = 1; i <= a.length; i++) {
    const next = [i]
    for (let j = 1; j <= b.length; j++) {
      next[j] = Math.min(next[j - 1] + 1, prev[j] + 1, prev[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1))
    }
    prev = next
  }
  return prev[b.length]
}
export function normalizeMortgageText(text: string): string {
  return text.toLowerCase().replace(/sisse\s+tulek/g, 'sissetulek')
    .replace(/\b(one|two|three|four|five|six|seven|eight|nine|ten)\s+grand\b/g,
      (_, word: string) => String(({ one: 1, two: 2, three: 3, four: 4, five: 5, six: 6, seven: 7, eight: 8, nine: 9, ten: 10 } as Record<string, number>)[word]) + 'k')
    .replace(/[\p{L}]+/gu, (word) => {
      if (word.length < 6 || mortgageWords.includes(word)) return word
      const candidates = mortgageWords.filter((known) =>
        known.length >= 6 && Math.abs(known.length - word.length) <= 2 &&
        editDistance(word, known) <= (word.length >= 9 ? 2 : 1))
      // Ambiguous corrections must never silently alter the user's intent.
      return candidates.length === 1 ? candidates[0] : word
    })
}


const NUM_WORDS: Record<string, number> = { null: 0, üks: 1, ühe: 1, kaks: 2, kahe: 2, kolm: 3, kolme: 3, neli: 4, nelja: 4, viis: 5, viie: 5 }
const MONEY = /(\d[\d\s.,]*\d|\d)\s*(k\b|tuh\w*|milj\w*)?\s*(%|€|eur\w*)?/gi

type Num = { value: number; pct: boolean; index: number; end: number }

function numbers(text: string): Num[] {
  const out: Num[] = []
  for (const m of text.matchAll(MONEY)) {
    let raw = m[1].replace(/\s/g, '')
    // "1.500" / "1,500" → thousands; "2,5" → decimal
    raw = /[.,]\d{3}$/.test(raw) ? raw.replace(/[.,]/g, '') : raw.replace(',', '.')
    let value = Number(raw)
    if (!Number.isFinite(value)) continue
    const mult = (m[2] || '').toLowerCase()
    if (mult === 'k' || mult.startsWith('tuh')) value *= 1000
    if (mult.startsWith('milj')) value *= 1_000_000
    out.push({ value, pct: m[3] === '%', index: m.index!, end: m.index! + m[0].length })
  }
  return out
}

// First number in the same clause after the keyword (or right before it)
function near(text: string, kw: RegExp, nums: Num[]): Num | undefined {
  const m = kw.exec(text)
  if (!m) return
  const at = m.index
  const after = nums.find((n) => n.index >= at && n.index - (at + m[0].length) < 40 && !/[.;!?]/.test(text.slice(at, n.index)))
  if (after) return after
  return [...nums].reverse().find((n) => n.end <= at && at - n.end < 25 && !/[.;!?,]/.test(text.slice(n.end, at)))
}

const CITIES = ['Tallinn', 'Tartu', 'Pärnu', 'Narva', 'Viljandi', 'Rakvere', 'Haapsalu', 'Kuressaare', 'Jõhvi', 'Võru', 'Valga', 'Paide', 'Rapla', 'Keila', 'Maardu', 'Saue', 'Viimsi', 'Harku', 'Rae', 'Saku', 'Kiili', 'Jõgeva', 'Põlva', 'Sillamäe', 'Elva']

export type Extraction = { patch: Partial<Application>; found: FieldKey[] }

/**
 * Pull loan-application fields out of a free-form Estonian message.
 * `expecting` = the field the Copilot just asked about; a bare answer ("1500", "Abielus") goes there.
 */
export function extract(text: string, app: Application, expecting?: FieldKey): Extraction {
  const t = ' ' + normalizeMortgageText(text) + ' '
  const nums = numbers(t)
  const p: Partial<Application> = {}
  const found = new Set<FieldKey>()
  const put = <K extends keyof Application>(k: K, v: Application[K], key: FieldKey) => {
    p[k] = v
    found.add(key)
  }
  const used = new Set<Num>()
  const take = (n?: Num) => (n && !used.has(n) ? (used.add(n), n) : undefined)

  // Other income first so "renditulu 300" doesn't count as salary
  const other = take(near(t, /renditul\w*|lisatul\w*|muu(d)? (sisse)?tul\w*|kõrvaltul\w*|rental income|other income/, nums))
  if (other) put('muu_sissetulek', other.value, 'muu_sissetulek')
  else if (/(muud?|lisa)\s*tulu(t)? (ei ole|pole)|pole (muud?|lisa)\s*tulu/.test(t)) put('muu_sissetulek', 0, 'muu_sissetulek')

  const income = take(near(t, /netopalk\w*|palk\w*|sissetulek\w*|teenin|saan (kätte|kuus)|kätte saan|net income|monthly income|take.home|take home|bring home|salary|i earn|i make/, nums))
  const explicitNetIncome = /\b(net|netto|netopalk|netosissetulek|take[ -]?home|bring[ -]?home|after[ -]?tax(?:es)?|kätte saan|kätte|pärast makse)\b/i.test(t)
  const explicitMonthlyIncome = /\b(month|monthly|per month|a month|each month|every month|kuus|igakuine|iga kuu)\b/i.test(t)
  if (income && !income.pct &&
      (expecting === 'igakuine_netosissetulek' || (explicitNetIncome && explicitMonthlyIncome)))
    put('igakuine_netosissetulek', income.value, 'igakuine_netosissetulek')

  // Loans / card limits
  if (/(laen\w*|kohustus\w*|liising\w*) (ei ole|pole)|pole (\w+ )?(laen|kohustus|liising)|ei ole (\w+ )?laen|laene pole|pole laene|võlgu pole|no (existing )?(loans?|debt)|without loans/.test(t)) put('praegused_laenumaksed', 0, 'praegused_laenumaksed')
  else {
    const loan = take(near(t, /autoliising\w*|liising\w*|järelmaks\w*|laenumaks\w*|väikelaen\w*|tarbimislaen\w*|õppelaen\w*|maksan .{0,20}laen\w*/, nums))
    if (loan && !loan.pct) put('praegused_laenumaksed', loan.value, 'praegused_laenumaksed')
  }
  if (/krediitkaar\w* (ei ole|pole)|pole (\w+ )?krediitkaar/.test(t)) put('krediitkaardi_limiidid', 0, 'krediitkaardi_limiidid')
  else {
    const card = take(near(t, /krediitkaar\w*|limiit\w*/, nums))
    if (card) put('krediitkaardi_limiidid', card.value, 'krediitkaardi_limiidid')
  }

  // Period: only with an explicit loan-term phrase, so "töötanud 3 aastat" is ignored
  const term = /(\d{1,3})\s*(aastat?|aastaks|aasta peale|years?|yrs?)\b/.exec(t) || /(periood|tähtaeg|laenu\w*|term|loan period)\D{0,20}(\d{1,3})\s*(aastat?|years?)?\b/.exec(t)
  if (term) {
    const y = Number(term[2] && /\d/.test(term[2]) ? term[2] : term[1])
    if (y >= 0 && y <= 100) {
      put('laenu_tahtaeg_aastates', y, 'laenu_tahtaeg_aastates')
      nums.filter((n) => n.value === y).forEach((n) => used.add(n))
    }
  }

  // Price & down payment
  const down = take(near(t, /sissemaks\w*|omafinantseering\w*|omaosalus\w*|oma raha\w*|down payment|deposit|put down/, nums))
  const price = take(near(t, /maksab|hind\w*|ostan|ostame|maksumus\w*|eest\b|väärt\w*|home price|property price|house price|costs?|buy|worth/, nums.filter((n) => n.value >= 10000 && !n.pct)))
  const priceVal = price ? price.value : app.kinnisvara_ostu_muugi_hind
  if (price) put('kinnisvara_ostu_muugi_hind', price.value, 'kinnisvara_ostu_muugi_hind')
  if (down) {
    const v = down.pct || down.value <= 100 ? Math.round((priceVal * down.value) / 100) : down.value
    if (v > 0) put('omafinantseering', v, 'omafinantseering')
  }

  // Property type & location
  const type = /korter|kahetoali|kolmetoali|\d-toali|apartment|flat/.test(t) ? 'Korter' : /ridaelam|ridamaja|paarismaja|terraced house|townhouse/.test(t) ? 'Ridaelamu' : /\bmaja(s|t|ja|le)?\b|eramaja|eramu|\bhouse\b/.test(t) ? 'Maja' : /krunt|krundi|\bmaa\b|\bplot\b/.test(t) ? 'Krunt' : ''
  if (type) put('kinnisvara_tyyp', type, 'kinnisvara_tyyp')
  const city = CITIES.find((c) => new RegExp(`\\b${c.toLowerCase().slice(0, Math.max(4, c.length - 1))}`).test(t))
  if (city) put('asukoht', city, 'asukoht')

  // Personal
  const marital = /vabaabielu/.test(t) ? 'Vabaabielus' : /abielus|abikaasa/.test(t) ? 'Abielus' : /vallali|üksik/.test(t) ? 'Vallaline' : /lahutat|lahutu/.test(t) ? 'Lahutatud' : /\blesk/.test(t) ? 'Lesk' : ''
  if (marital) put('perekonnaseis', marital, 'perekonnaseis')
  if (/(last|lapsi|ülalpeetav\w*) (ei ole|pole)|pole (\w+ )?(last|lapsi|ülalpeetav)/.test(t)) put('ulalpeetavate_arv', 0, 'ulalpeetavate_arv')
  else {
    const kids = /(\d|null|üks|ühe|kaks|kahe|kolm|kolme|neli|nelja|viis|viie)\s+(last|laps\w*|ülalpeetav\w*)/.exec(t) || /(lapsi|last|ülalpeetavaid)\s+(\d)/.exec(t)
    if (kids) {
      const raw = /\d/.test(kids[1]) ? kids[1] : /\d/.test(kids[2]) ? kids[2] : kids[1]
      put('ulalpeetavate_arv', /\d/.test(raw) ? Number(raw) : NUM_WORDS[raw] ?? 0, 'ulalpeetavate_arv')
    }
  }
  const email = /[\w.+-]+@[\w-]+(\.[\w-]+)+/.exec(text)
  if (email) put('email', email[0], 'email')
  const phone = /(\+372[\s-]?)?\b5\d{3}[\s-]?\d{3,4}\b(?!\s*(€|eur|%))/i.exec(text)
  if (phone) put('telefon', phone[0].trim(), 'telefon')
  const bd = /\b(\d{1,2})\.(\d{1,2})\.(19\d{2}|20\d{2})\b/.exec(text)
  if (bd) put('synniaeg', `${bd[3]}-${bd[2].padStart(2, '0')}-${bd[1].padStart(2, '0')}`, 'synniaeg')

  const job = /tähtajatu|alaline|püsiv/.test(t) ? 'Tähtajatu tööleping' : /tähtajali/.test(t) ? 'Tähtajaline tööleping' : /\bfie\b|füüsilisest isikust/.test(t) ? 'FIE' : /ettevõtja|oma firma|oma ettevõt/.test(t) ? 'Ettevõtja' : ''
  if (job) put('toosuhe', job, 'toosuhe')

  if (/\b(?:we(?:'re| are)\s+(?:two|2)\s+(?:people|applicants)\s+(?:buying|purchasing)|(?:two|2)\s+(?:people|applicants)\s+(?:are\s+)?(?:buying|purchasing)|buying\s+together|applying\s+together|apply\s+jointly|ostame\s+kahekesi|taotleme\s+kahekesi|kahekesi\s+ostame)\b/i.test(t))
    put('kaastaotleja', true, 'kaastaotleja')
  else if (/\b(?:i(?:'m| am)\s+buying\s+alone|buying\s+by\s+myself|ostan\s+üksi|taotlen\s+üksi)\b/i.test(t))
    put('kaastaotleja', false, 'kaastaotleja')

  // A bare answer to the question just asked
  if (expecting && !found.has(expecting)) {
    const f = field(expecting)
    const chip = f.chips?.find((c) => c.toLowerCase() === text.trim().toLowerCase())
    const free = nums.find((n) => !used.has(n))
    const plainNumericAnswer = /^\s*\d[\d\s.,]*(?:\s*(?:€|eur|k|tuhat|years?|aastat?))?\s*$/i.test(text)
    const expectedWords: Partial<Record<FieldKey, RegExp>> = {
      kinnisvara_ostu_muugi_hind: /hind|maksab|kodu|korter|maja|ostan|price|house|home|costs?|looking at|worth/i,
      igakuine_netosissetulek: /sissetulek|palk|teenin|saan|income|salary|earn|make|take.home|bring.home/i,
      praegused_laenumaksed: /laen|liising|järelmaks|võlg|loan|debt|payment/i,
      laenu_tahtaeg_aastates: /periood|tähtaeg|aastat?|year|term|laenu/i,
      omafinantseering: /sissemaks|omaosalus|down payment|deposit|put down/i,
    }
    const matchesContext = plainNumericAnswer || (expectedWords[expecting]?.test(t) ?? true)
    if (expecting === 'kinnisvara_tyyp' || expecting === 'toosuhe' || expecting === 'perekonnaseis') {
      if (chip) put(expecting, chip, expecting)
    } else if (expecting === 'asukoht') {
      const s = text.trim()
      if (s.length >= 2 && s.length <= 40 && !/\d/.test(s) &&
          s.trim().split(/\s+/).length <= 3 && !/palk|income|sissetulek|hind|laen/i.test(s)) {
        put('asukoht', s[0].toUpperCase() + s.slice(1), 'asukoht')
      }
    } else if (expecting === 'eesnimi' || expecting === 'perenimi') {
      const s = text.trim()
      if (/^[\p{L}-]{2,30}$/u.test(s)) {
        const [fi, la] = [first(app), last(app)]
        put('nimi', expecting === 'eesnimi' ? `${s} ${la}`.trim() : `${fi} ${s}`.trim(), expecting)
      }
    } else if (/^(ei|pole|ei ole|0|null|puudub|none|no loans|no debt)\b/.test(text.trim().toLowerCase()) && ['muu_sissetulek', 'praegused_laenumaksed', 'krediitkaardi_limiidid', 'ulalpeetavate_arv'].includes(expecting)) {
      put(expecting as 'muu_sissetulek', 0, expecting)
    } else if (expecting === 'laenu_tahtaeg_aastates' && free && matchesContext && free.value <= 100) {
      put('laenu_tahtaeg_aastates', free.value, expecting)
    } else if (expecting === 'omafinantseering' && free && matchesContext) {
      put('omafinantseering', free.pct || free.value <= 100 ? Math.round((priceVal * free.value) / 100) : free.value, expecting)
    } else if (free && !free.pct && matchesContext && ['kinnisvara_ostu_muugi_hind', 'igakuine_netosissetulek', 'muu_sissetulek', 'praegused_laenumaksed', 'krediitkaardi_limiidid', 'ulalpeetavate_arv'].includes(expecting)) {
      put(expecting as 'igakuine_netosissetulek', free.value, expecting)
    } else if (chip && /^pole|^\D*pole$/i.test(chip)) {
      put(expecting as 'muu_sissetulek', 0, expecting)
    }
  }

  // Keep the loan amount in sync with price − down payment
  const hind = p.kinnisvara_ostu_muugi_hind ?? app.kinnisvara_ostu_muugi_hind
  const oma = p.omafinantseering ?? app.omafinantseering
  if ((found.has('kinnisvara_ostu_muugi_hind') || found.has('omafinantseering')) && hind) p.laenusumma = Math.max(0, hind - (oma || 0))

  return { patch: p, found: [...found] }
}

// Birth date from an Estonian personal code (GYYMMDD…)
export function birthFromCode(code: string): string {
  if (!/^[1-6]\d{10}$/.test(code)) return ''
  const century = { 1: 1800, 2: 1800, 3: 1900, 4: 1900, 5: 2000, 6: 2000 }[Number(code[0]) as 1] ?? 1900
  return `${century + Number(code.slice(1, 3))}-${code.slice(3, 5)}-${code.slice(5, 7)}`
}

export type Question = { text: string; field: FieldKey; chips?: readonly string[] }

// Next question: first missing field (backend list wins when present), with a related ask bundled in
export function nextQuestion(app: Application, missingApi?: string[]): Question | null {
  const missing = (f: Field) => (missingApi ? missingApi.some((m) => m.toLowerCase().endsWith(f.api.toLowerCase())) : !isKnown(app, f.key))
  const req = REQUIRED.find(missing) ?? FIELDS.find((f) => !f.required && !isKnown(app, f.key))
  if (!req) return null
  const pair: Partial<Record<FieldKey, FieldKey>> = { kinnisvara_tyyp: 'asukoht', igakuine_netosissetulek: 'toosuhe', telefon: 'email' }
  const second = pair[req.key]
  if (req.key === 'kinnisvara_ostu_muugi_hind') return { text: 'Räägi kodust: mis tüüpi see on, kus asub ja mis see maksab?', field: req.key }
  if (second && !isKnown(app, second)) {
    if (req.key === 'kinnisvara_tyyp') return { text: 'Mis tüüpi kodu see on ja kus see asub?', field: req.key, chips: req.chips }
    if (req.key === 'igakuine_netosissetulek') return { text: 'Kui palju sa kuus kätte saad ja mis vormis töötad? Näiteks „netopalk 2400 €, tähtajatu tööleping”.', field: req.key }
    return { text: req.question, field: req.key }
  }
  return { text: req.question, field: req.key, chips: req.chips }
}
