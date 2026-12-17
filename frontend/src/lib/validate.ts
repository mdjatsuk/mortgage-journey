import type { Application } from '../data'
import type { FieldKey } from './extract'
import type { Locale } from '../i18n'

const messages = {
  property: { et: 'Kinnisvara hind peab olema vähemalt 15 000 € ja kuni 10 000 000 €.', en: 'Property price must be between €15,000 and €10,000,000.' },
  down: { et: 'Sissemakse peab olema suurem kui 0 € ja väiksem kui kinnisvara hind.', en: 'Down payment must be above €0 and lower than the property price.' },
  term: { et: 'Vali laenuperiood 1–30 aastat.', en: 'Choose a loan term between 1 and 30 years.' },
  income: { et: 'Igakuine netosissetulek peab olema suurem kui 0 € ja kuni 100 000 €.', en: 'Monthly net income must be above €0 and at most €100,000.' },
  loans: { et: 'Laenumaksed peavad olema vahemikus 0–100 000 €.', en: 'Existing loan payments must be between €0 and €100,000.' },
  other: { et: 'Muu sissetulek peab olema vahemikus 0–100 000 €.', en: 'Other income must be between €0 and €100,000.' },
} as const

export const scenarioFields: FieldKey[] = [
  'kinnisvara_ostu_muugi_hind', 'omafinantseering', 'kinnisvara_tyyp',
  'asukoht', 'laenu_tahtaeg_aastates', 'igakuine_netosissetulek', 'praegused_laenumaksed',
]

export function validateScenario(app: Application, known: readonly string[], locale: Locale): string | null {
  const has = (key: string) => known.includes(key)
  const valid = (n: number, min: number, max: number) => Number.isFinite(n) && n >= min && n <= max
  if (has('kinnisvara_ostu_muugi_hind') && !valid(app.kinnisvara_ostu_muugi_hind, 15_000, 10_000_000)) return messages.property[locale]
  if (has('omafinantseering') && (!valid(app.omafinantseering, 1, 10_000_000) ||
    (has('kinnisvara_ostu_muugi_hind') && app.omafinantseering >= app.kinnisvara_ostu_muugi_hind))) return messages.down[locale]
  if (has('laenu_tahtaeg_aastates') && (!Number.isInteger(app.laenu_tahtaeg_aastates) ||
    !valid(app.laenu_tahtaeg_aastates, 1, 30))) return messages.term[locale]
  if (has('igakuine_netosissetulek') && !valid(app.igakuine_netosissetulek, 1, 100_000)) return messages.income[locale]
  if (has('praegused_laenumaksed') && !valid(app.praegused_laenumaksed, 0, 100_000)) return messages.loans[locale]
  if (has('muu_sissetulek') && !valid(app.muu_sissetulek, 0, 100_000)) return messages.other[locale]
  return null
}

export type ApplicantDetails = {
  firstName: string; lastName: string; birthDate: string; email: string;
  phone: string; dependants: number; maritalStatus: string; employmentType: string;
}
export type ApplicantField = keyof ApplicantDetails

/** Per-field messages for inline, accessible validation. No backend validation is bypassed. */
export function validateContactDetailsFields(input: ApplicantDetails, locale: Locale): Partial<Record<ApplicantField, string>> {
  const en = locale === 'en'
  const errors: Partial<Record<ApplicantField, string>> = {}
  const namePattern = /^[\p{L}\p{M}' -]{2,80}$/u
  if (!namePattern.test(input.firstName.trim()))
    errors.firstName = en ? 'Enter a valid first name (at least 2 letters).' : 'Sisesta korrektne eesnimi (vähemalt 2 tähte).'
  if (!namePattern.test(input.lastName.trim()))
    errors.lastName = en ? 'Enter a valid last name (at least 2 letters).' : 'Sisesta korrektne perekonnanimi (vähemalt 2 tähte).'

  const birth = new Date(input.birthDate + 'T12:00:00Z')
  if (!/^\d{4}-\d{2}-\d{2}$/.test(input.birthDate) || !Number.isFinite(birth.getTime()) ||
      birth.toISOString().slice(0, 10) !== input.birthDate) {
    errors.birthDate = en ? 'Enter a valid date of birth.' : 'Sisesta korrektne sünniaeg.'
  } else {
    const today = new Date()
    const age = today.getUTCFullYear() - birth.getUTCFullYear() -
      (today.getUTCMonth() < birth.getUTCMonth() || (today.getUTCMonth() === birth.getUTCMonth() &&
        today.getUTCDate() < birth.getUTCDate()) ? 1 : 0)
    if (age < 18 || age > 100)
      errors.birthDate = en ? 'The applicant must be aged 18–100.' : 'Taotleja vanus peab olema 18–100 aastat.'
  }
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(input.email.trim()))
    errors.email = en ? 'Enter a valid email address.' : 'Sisesta korrektne e-posti aadress.'
  if (!/^\+?[\d\s()-]{7,20}$/.test(input.phone.trim()) ||
      input.phone.replace(/\D/g, '').length < 7)
    errors.phone = en ? 'Enter a valid phone number.' : 'Sisesta korrektne telefoninumber.'
  if (!Number.isInteger(input.dependants) || input.dependants < 0 || input.dependants > 20)
    errors.dependants = en ? 'Enter a number from 0 to 20.' : 'Sisesta arv vahemikus 0–20.'
  if (!input.maritalStatus) errors.maritalStatus = en ? 'Select your marital status.' : 'Vali perekonnaseis.'
  if (!input.employmentType) errors.employmentType = en ? 'Select your employment type.' : 'Vali töösuhte liik.'
  return errors
}
export function validateContactDetails(input: ApplicantDetails, locale: Locale): string | null {
  return Object.values(validateContactDetailsFields(input, locale))[0] ?? null
}
