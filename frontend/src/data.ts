export type AppState =
  | 'draft'
  | 'collecting_info'
  | 'collecting_documents'
  | 'ready_to_send'
  | 'sent_to_banks'
  | 'offers_partial'
  | 'offers_ready'
  | 'decided'
  | 'submitted'

export type AgentId = 'intake' | 'document' | 'analysis' | 'explainer'

export const AGENTS: Record<AgentId, { name: string; role: string }> = {
  intake: { name: 'Andmete assistent', role: 'Aitab taotluse täita' },
  document: { name: 'Dokumentide assistent', role: 'Kontrollib faile' },
  analysis: { name: 'Analüüsi assistent', role: 'Võrdleb pakkumisi' },
  explainer: { name: 'Selgitaja', role: 'Selgitab mõisteid' },
}

export const BANKS = ['Pank A', 'Pank B', 'Pank C'] as const
export type Bank = (typeof BANKS)[number]

export const ENUMS = {
  laenu_eesmark: ['Kinnisvara ost, vara valitud', 'Uurin võimalusi ja otsin sobivat vara', 'Renoveerimine', 'Elamu ehitus', 'Maa ost', 'Koduvahetus', 'Muu'],
  haridus: ['Põhiharidus', 'Keskharidus', 'Kutseharidus', 'Rakenduslik kõrgharidus', 'Kõrgem haridus'],
  ametikoha_liik: ['Tööline', 'Spetsialist/Kontoritöötaja', 'Vanemspetsialist', 'Keskastmejuht', 'Tippjuht', 'Ettevõtte omanik/osanik', '(Üli)õpilane', 'Pensionär', 'Kodune', 'Töötu', 'FIE'],
  tootatud_aeg_ametikohal: ['Katseaeg', 'kuni 1 aasta', 'kuni 2 aastat', 'kuni 3 aastat', 'kuni 4 aastat', 'kuni 5 aastat', 'Enam kui 5 aastat'],
  tooandja_tegevusvaldkond: ['Põllumajandus (sh metsandus, kalandus, jahindus)', 'Ehitus', 'Tööstus', 'Kaubandus, isikuteenindus', 'Transport, veondus, side', 'Finantsvahendus', 'Haridus, kultuur', 'Kinnisvaraalane tegevus', 'Infotehnoloogia', 'Õigusabi, auditeerimine jm äritegevus', 'Tervishoid ja sotsiaalhooldus', 'Avalik haldus ja riigikaitse'],
  perekonnaseis: ['Vallaline', 'Abielus', 'Vabaabielus', 'Lahutatud', 'Lesk'],
  leibkond: ['Ülalpeetavatega pere, üks sissetuleku saaja', 'Ülalpeetavatega pere, kaks sissetuleku saajat', 'Üks sissetuleku saaja', 'Kaks sissetuleku saajat'],
  kohustuse_liik: ['käendus', 'laen', 'liising', 'järelmaks', 'ajatatud maksuvõlg', 'elatis', 'muu'],
} as const

export type Kohustus = { kohustuse_liik: string; finantseerija: string; jaak_limiit: number; kuumakse: number }

export interface Application {
  nimi: string
  isikukood: string
  laenu_eesmark: string
  kuulutuse_link: string
  praegused_laenumaksed: number
  laenu_tahtaeg_aastates: number
  kinnisvara_ostu_muugi_hind: number
  sissemakse_protsent: '15' | '20' | '25' | 'muu'
  omafinantseering: number
  laenusumma: number
  sooduskood: string
  vara_uksikasjad: string
  haridus: string
  ametikoha_liik: string
  ametinimetus: string
  tootatud_aeg_ametikohal: string
  tooandja_nimi: string
  tooandja_tegevusvaldkond: string
  telefon: string
  email: string
  aadress: string
  perekonnaseis: string
  leibkond: string
  ulalpeetavate_arv: number
  kaastaotleja: boolean
  igakuine_netosissetulek: number
  muud_sissetulekud_olemas: boolean
  renditulu: number
  sotsiaaltoetused: number
  muu_sissetulek: number
  leibkonna_kommunaalkulud_yyr: number
  saan_tulu_enda_ettevottest: boolean
  kohustusi_valjaspool_panka: boolean
  kohustused: Kohustus[]
  kasutaja_intress: number | null
  // Fields collected by the chat intake (mirror the backend sections)
  synniaeg: string
  toosuhe: string
  krediitkaardi_limiidid: number
  kinnisvara_tyyp: string
  asukoht: string
  teada: string[] // field keys the user has confirmed – 0 can be a real answer
}

export const EMPTY_APP: Application = {
  nimi: '',
  isikukood: '',
  laenu_eesmark: 'Kinnisvara ost, vara valitud',
  kuulutuse_link: '',
  praegused_laenumaksed: 0,
  laenu_tahtaeg_aastates: 30,
  kinnisvara_ostu_muugi_hind: 0,
  sissemakse_protsent: '15',
  omafinantseering: 0,
  laenusumma: 0,
  sooduskood: '',
  vara_uksikasjad: '',
  haridus: '',
  ametikoha_liik: '',
  ametinimetus: '',
  tootatud_aeg_ametikohal: '',
  tooandja_nimi: '',
  tooandja_tegevusvaldkond: '',
  telefon: '',
  email: '',
  aadress: '',
  perekonnaseis: '',
  leibkond: '',
  ulalpeetavate_arv: 0,
  kaastaotleja: false,
  igakuine_netosissetulek: 0,
  muud_sissetulekud_olemas: false,
  renditulu: 0,
  sotsiaaltoetused: 0,
  muu_sissetulek: 0,
  leibkonna_kommunaalkulud_yyr: 180,
  saan_tulu_enda_ettevottest: false,
  kohustusi_valjaspool_panka: false,
  kohustused: [],
  kasutaja_intress: null,
  synniaeg: '',
  toosuhe: '',
  krediitkaardi_limiidid: 0,
  kinnisvara_tyyp: '',
  asukoht: '',
  teada: [],
}

export type DocStatus = 'missing' | 'checking' | 'uploaded' | 'verified' | 'invalid'
export type Doc = {
  id: string
  title: string
  description: string
  banks: Bank[]
  status: DocStatus
  fileName?: string
  feedback?: string
  optional?: boolean
}

export const DOCS: Doc[] = [
  { id: 'statement', title: 'Pangaväljavõte (6 kuud)', description: 'Kõigi kontode liikumised viimase 6 kuu kohta.', banks: ['Pank A', 'Pank B', 'Pank C'], status: 'missing', optional: true },
  { id: 'employment', title: 'Tööleping', description: 'Kehtiv tööleping, kust on näha ametikoht ja töötasu.', banks: ['Pank A', 'Pank B', 'Pank C'], status: 'missing', optional: true },
  { id: 'contract', title: 'Müügileping või broneerimisleping', description: 'Dokument, mis näitab vara hinda ja müüjat.', banks: ['Pank A', 'Pank B', 'Pank C'], status: 'missing', optional: true },
  { id: 'valuation', title: 'Kinnisvara hindamisakt', description: 'Litsentseeritud hindaja hinnang vara väärtusele.', banks: ['Pank A', 'Pank B', 'Pank C'], status: 'missing', optional: true },
]

export const DOC_FEEDBACK: Record<string, string> = {
  statement: 'Fail sobib – väljavõte katab viimased 6 kuud.',
  employment: 'Fail sobib – tööleping on kehtiv ja allkirjastatud.',
  contract: 'Fail sobib – leping sisaldab hinda ja osapooli.',
  valuation: 'Fail sobib – hindamisakt on alla 6 kuu vana.',
}

export type Offer = {
  bank: Bank
  margin: number
  fixed: boolean
  apr: number
  fees: number
  flexibility: number // 0..1
  conditions: string[]
}

export const OFFERS: Record<Bank, Offer | 'declined'> = {
  'Pank A': { bank: 'Pank A', margin: 1.65, fixed: false, apr: 4.31, fees: 450, flexibility: 0.6, conditions: ['Palgakonto Pank A-s', 'Kodukindlustus kohustuslik'] },
  'Pank B': { bank: 'Pank B', margin: 1.49, fixed: false, apr: 4.12, fees: 690, flexibility: 0.4, conditions: ['Elukindlustus kohustuslik', 'Lepingutasu 0,5%'] },
  'Pank C': { bank: 'Pank C', margin: 1.95, fixed: true, apr: 4.58, fees: 300, flexibility: 0.9, conditions: ['5 a fikseeritud intress', 'Tasuta ennetähtaegne tagastus'] },
}

export const GLOSSARY: Record<string, string> = {
  marginaal: 'Marginaal on panga enda lisand intressile. See jääb kogu laenu ajaks samaks. Sinu intress = Euribor + marginaal.',
  euribor: 'Euribor on Euroopa pankade omavaheline laenuintress. See muutub ajas, tavaliselt vaadatakse 6 kuu Euribori, ja sellega muutub ka sinu kuumakse.',
  kuumakse: 'Kuumakse on summa, mille maksad pangale iga kuu. See sisaldab nii laenu tagasimakset kui intressi.',
  ltv: 'LTV näitab, kui suure osa vara hinnast moodustab laen. Näiteks 85% tähendab, et 15% maksad ise.',
  sissemakse: 'Sissemakse ehk omafinantseering on osa vara hinnast, mille maksad oma rahast. Tavaliselt vähemalt 15%.',
  krkm: 'KKM ehk krediidi kulukuse määr näitab laenu kogukulu aastas koos kõigi tasudega. Selle abil saab pakkumisi ausalt võrrelda.',
  fikseeritud: 'Fikseeritud intress jääb kokkulepitud ajaks samaks, ka siis kui Euribor tõuseb. Ujuv intress muutub koos Euriboriga.',
  dsti: 'Pangad lubavad laenude kuumakseteks kasutada kuni umbes 40% sinu netosissetulekust. Nii jääb igapäevaeluks piisavalt raha.',
}

export function answer(q: string): string {
  const s = q.toLowerCase()
  if (s.includes('marginaal')) return GLOSSARY.marginaal
  if (s.includes('euribor')) return GLOSSARY.euribor
  if (s.includes('kkm') || s.includes('kulukus') || s.includes('apr')) return GLOSSARY.krkm
  if (s.includes('ltv')) return GLOSSARY.ltv
  if (s.includes('sissemaks') || s.includes('omafin')) return GLOSSARY.sissemakse
  if (s.includes('fiks') || s.includes('ujuv')) return GLOSSARY.fikseeritud
  if (s.includes('kuumaks')) return GLOSSARY.kuumakse
  if (s.includes('40') || s.includes('maksevõime') || s.includes('palju')) return GLOSSARY.dsti
  return 'Saan selgitada marginaali, Euribori, KKM-i, LTV-d, sissemakset ja fikseeritud intressi.'
}

export function answerEnglish(q: string): string {
  const s = q.toLowerCase()
  if (s.includes('margin')) return 'The margin is the bank’s addition to the interest rate. It remains the same for the duration of the loan. Your interest rate equals Euribor plus the margin.'
  if (s.includes('euribor')) return 'Euribor is the interest rate at which European banks lend to one another. It changes over time, and your monthly payment changes with it.'
  if (s.includes('apr') || s.includes('cost')) return 'APR shows the total annual cost of the loan, including fees. It helps you compare offers fairly.'
  if (s.includes('ltv')) return 'LTV shows how much of the property price is covered by the loan. For example, 85% LTV means you pay 15% yourself.'
  if (s.includes('down payment')) return 'The down payment is the part of the property price you pay from your own funds. It is usually at least 15%.'
  if (s.includes('fixed') || s.includes('variable')) return 'A fixed interest rate stays the same for the agreed period. A variable rate changes with Euribor.'
  if (s.includes('monthly payment')) return 'The monthly payment is the amount you pay the bank each month, including both principal and interest.'
  return 'I can explain margin, Euribor, APR, LTV, down payments, and fixed or variable interest rates.'
}
