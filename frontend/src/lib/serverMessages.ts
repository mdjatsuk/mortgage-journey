import type { Locale } from '../i18n'

export type ServerIssue = { code?: string; field?: string | null; message?: string }
export type DocumentComparison = {
  fieldPath: string; status: string
  applicationValue: string | null; documentValue: string | null
  explanation: string
}

// Server codes are stable API contracts. The user sees language-specific
// explanations; English server free text must not leak into the Estonian UI.
const messages: Record<string, { et: string; en: string }> = {
  APPLICATION_NOT_FOUND: { et: 'Taotlust ei leitud. Alusta vajadusel uut demotaotlust.', en: 'Application not found. Start a new demo application if necessary.' },
  INVALID_SUBMISSION_STATE: { et: 'Selles etapis ei saa taotlust muuta.', en: 'The application cannot be changed at this stage.' },
  APPLICATION_INCOMPLETE: { et: 'Täida enne jätkamist kõik nõutavad väljad.', en: 'Complete all required fields before continuing.' },
  VALIDATION_FAILED: { et: 'Kontrolli sisestatud andmeid ja paranda vead.', en: 'Please check and correct the entered information.' },
  INVALID_REQUEST: { et: 'Päringu andmed ei ole korrektsed.', en: 'The request contains invalid data.' },
  OFFERS_UNAVAILABLE: { et: 'Kehtivaid näidispakkumisi pole. Arvuta pakkumised uuesti.', en: 'There are no current simulated offers. Recalculate the offers.' },
  OFFERS_REQUIRED: { et: 'Enne kinnitamist arvuta näidispakkumised uuesti.', en: 'Generate current simulated offers before confirming.' },
  NO_ELIGIBLE_OFFERS: { et: 'Ükski näidispakkumine ei vasta praegu tingimustele.', en: 'None of the simulated offers currently meets the modeled conditions.' },
  OFFER_SELECTION_REQUIRED: { et: 'Vali enne jätkamist sobiv näidispakkumine.', en: 'Choose an eligible simulated offer before continuing.' },
  SELECTED_OFFER_INVALID: { et: 'Varem valitud näidispakkumine ei vasta enam tingimustele.', en: 'The previously selected simulated offer is no longer eligible.' },
  APPLICATION_ALREADY_SUBMITTED: { et: 'See demotaotlus on juba kinnitatud.', en: 'This demo application has already been confirmed.' },
  APPLICATION_NOT_READY: { et: 'Taotlus ei ole veel kinnitamiseks valmis.', en: 'The application is not yet ready to confirm.' },
  SUBMISSION_CONFIRMATION_REQUIRED: { et: 'Demotaotluse kinnitamiseks on vaja sinu nõusolekut.', en: 'Your explicit confirmation is required for this demo application.' },
  DOCUMENT_WARNINGS_ACKNOWLEDGEMENT_REQUIRED: { et: 'Enne jätkamist tutvu dokumendihoiatustega ja kinnita need.', en: 'Review and acknowledge document warnings before continuing.' },
  DOCUMENT_FILE_REQUIRED: { et: 'Vali üleslaadimiseks fail.', en: 'Choose a file to upload.' },
  DOCUMENT_SIZE_INVALID: { et: 'Fail peab olema suurem kui 0 baiti ja kuni 5 MB.', en: 'The file must be larger than 0 bytes and no larger than 5 MB.' },
  DOCUMENT_TOO_COMPLEX: { et: 'Faili ei saa automaatselt töödelda. Proovi lihtsamat PDF- või TXT-faili.', en: 'The document is too complex to process. Try a simpler PDF or TXT file.' },
  DOCUMENT_UNSUPPORTED_MEDIA_TYPE: { et: 'Seda failitüüpi ei toetata. Kasuta PDF- või TXT-faili.', en: 'This file type is not supported. Use PDF or TXT.' },
  DOCUMENT_AI_TIMEOUT: { et: 'Dokumendi analüüs võttis liiga kaua aega. Proovi uuesti.', en: 'Document analysis timed out. Please try again.' },
  DOCUMENT_AI_INVALID_RESPONSE: { et: 'Dokumendi automaatne analüüs ebaõnnestus. Kontrolli faili käsitsi.', en: 'Automatic document analysis failed. Review the document manually.' },
  DOCUMENT_ANALYSIS_IN_PROGRESS: { et: 'Dokumendi analüüs on juba käimas. Proovi varsti uuesti.', en: 'Document analysis is already in progress. Try again shortly.' },
  SCENARIO_NOT_FOUND: { et: 'Esialgset stsenaariumi ei leitud. Arvuta pakkumised uuesti.', en: 'The preliminary scenario was not found. Recalculate your offers.' },
  SCENARIO_MISSING: { et: 'Esialgne stsenaarium puudub. Arvuta näidispakkumised uuesti.', en: 'The preliminary scenario is missing. Recalculate the simulated offers.' },
  SCENARIO_ALREADY_CONVERTED: { et: 'See stsenaarium on juba taotlusega seotud.', en: 'This scenario has already been linked to an application.' },
  DOWN_PAYMENT_TOO_LOW: { et: 'Sissemakse peab olema vähemalt 15% kodu hinnast.', en: 'The down payment must be at least 15% of the home price.' },
  DOWN_PAYMENT_EXCEEDS_PRICE: { et: 'Sissemakse ei saa olla suurem kui kodu hind.', en: 'The down payment cannot exceed the home price.' },
  INVALID_EMAIL: { et: 'Sisesta korrektne e-posti aadress.', en: 'Enter a valid email address.' },
  AUTH_START_FAILED: { et: 'Demo Smart-ID sisselogimist ei saanud alustada.', en: 'Could not start demo Smart-ID authentication.' },
  AUTH_CONFIRM_FAILED: { et: 'Demo Smart-ID kinnitamine ebaõnnestus.', en: 'Demo Smart-ID confirmation failed.' },
  AUTH_TOKEN_MISSING: { et: 'Demo sisselogimine ei tagastanud juurdepääsutõendit.', en: 'Demo authentication did not return an access token.' },
  AUTH_TOKEN_INVALID: { et: 'Demo sisselogimise tõend on vigane.', en: 'The demo access token is invalid.' },
  AUTH_NAME_MISSING: { et: 'Demo sisselogimine ei tagastanud nime.', en: 'Demo authentication did not return a name.' },
}
const fields: Record<string, { et: string; en: string }> = {
  'personalInfo': { et: 'taotleja nimi', en: 'applicant name' },
  'personalInfo.firstName': { et: 'eesnimi', en: 'first name' },
  'personalInfo.lastName': { et: 'perekonnanimi', en: 'last name' },
  'personalInfo.birthDate': { et: 'sünniaeg', en: 'date of birth' },
  'personalInfo.email': { et: 'e-post', en: 'email' },
  'personalInfo.phone': { et: 'telefon', en: 'phone number' },
  'employmentInfo.monthlyNetIncome': { et: 'kuine netosissetulek', en: 'monthly net income' },
  'employmentInfo.employmentType': { et: 'töösuhe', en: 'employment type' },
  'financialInfo.existingLoanPayments': { et: 'olemasolevad laenumaksed', en: 'existing loan payments' },
  'propertyInfo.propertyPrice': { et: 'kinnisvara hind', en: 'property price' },
  'propertyInfo.downPayment': { et: 'sissemakse', en: 'down payment' },
  'propertyInfo.location': { et: 'asukoht', en: 'location' },
  'propertyInfo.propertyType': { et: 'vara tüüp', en: 'property type' },
}
export function fieldName(field: string | null | undefined, locale: Locale): string {
  if (!field) return locale === 'et' ? 'andmed' : 'details'
  const key = field.replace(/^\$\./, '')
  return fields[key]?.[locale] ?? (locale === 'et' ? 'vastav väli' : 'the relevant field')
}
export function localizeServerIssue(issue: ServerIssue, locale: Locale): string {
  const code = issue.code ?? ''
  if (messages[code]) return messages[code][locale]
  if (code.startsWith('MISSING_'))
    return locale === 'et' ? 'Puudub nõutav väli: ' + fieldName(issue.field, locale) + '.'
      : 'Required field is missing: ' + fieldName(issue.field, locale) + '.'
  if (code.startsWith('INVALID_'))
    return locale === 'et' ? 'Kontrolli välja: ' + fieldName(issue.field, locale) + '.'
      : 'Check the value of ' + fieldName(issue.field, locale) + '.'
  return locale === 'et' ? 'Kontrolli taotluse andmeid ja proovi uuesti.'
    : 'Review your application information and try again.'
}
export function localizeBackendError(error: unknown, locale: Locale): string {
  const candidate = error as { code?: string; issues?: ServerIssue[]; message?: string } | null
  if (candidate?.code) {
    const main = messages[candidate.code]?.[locale] ??
      (locale === 'et' ? 'Päring ebaõnnestus. Proovi uuesti.' : 'Request failed. Please retry.')
    const issues = candidate.issues?.slice(0, 3).map((issue) => localizeServerIssue(issue, locale))
      .filter((issue) => issue !== main) ?? []
    return [main, ...new Set(issues)].join(' ')
  }
  // Errors created locally already use the chosen language.
  if (error instanceof Error) {
    if (/Failed to fetch|NetworkError|Network request failed|Load failed/i.test(error.message))
      return locale === 'et' ? 'Ühendus serveriga ebaõnnestus. Kontrolli ühendust ja proovi uuesti.'
        : 'Unable to connect to the server. Check your connection and try again.'
    return error.message
  }
  return locale === 'et' ? 'Tekkis ootamatu viga. Proovi uuesti.' : 'An unexpected error occurred. Please retry.'
}
export function localizeDocumentComparison(comparison: DocumentComparison, locale: Locale): string {
  const label = fieldName(comparison.fieldPath, locale)
  switch (comparison.status) {
    case 'match':
      return locale === 'et' ? 'Dokumendi ja taotluse ' + label + ' kattuvad.'
        : 'Document and application ' + label + ' match.'
    case 'mismatch': {
      if (comparison.fieldPath === 'employmentInfo.monthlyNetIncome') {
        const entered = Number(comparison.applicationValue)
        const extracted = Number(comparison.documentValue)
        if (comparison.applicationValue !== null && comparison.documentValue !== null &&
            Number.isFinite(entered) && Number.isFinite(extracted)) {
          const diff = Math.abs(entered - extracted).toLocaleString(locale === 'et' ? 'et-EE' : 'en-GB')
          const lower = extracted < entered
          return locale === 'et'
            ? 'Dokumendi kuine netosissetulek on ' + diff + ' € ' +
              (lower ? 'väiksem' : 'suurem') + ' kui taotluses.'
            : 'The document monthly net income is €' + diff + ' ' +
              (lower ? 'lower' : 'higher') + ' than the application value.'
        }
      }
      return locale === 'et' ? 'Dokumendi ja taotluse ' + label + ' erinevad.'
        : 'Document and application ' + label + ' differ.'
    }
    case 'application_value_missing':
      return locale === 'et' ? 'Taotluses puudub võrdlemiseks ' + label + '.'
        : 'The application is missing ' + label + ' for comparison.'
    case 'currency_mismatch':
      return locale === 'et' ? 'Dokumendi valuuta ei ole euro; väärtusi ei võrreldud.'
        : 'Document currency is not EUR; values were not compared.'
    case 'period_mismatch':
      return locale === 'et' ? 'Dokumendi periood ei ole kuupõhine; väärtusi ei võrreldud.'
        : 'Document period is not monthly; values were not compared.'
    default:
      return locale === 'et' ? 'Dokumendilt ei saanud usaldusväärselt tuvastada: ' + label + '.'
        : 'Could not reliably extract ' + label + ' from the document.'
  }
}
const warningRules: { match: RegExp; et: string; en: string }[] = [
  { match: /out of date because relevant application|ei ole enam ajakohane/i, et: 'Dokumendianalüüs võib olla aegunud, sest taotluse andmed muutusid. Kontrolli tulemused uuesti.', en: 'Document analysis may be outdated because application details changed. Review the results again.' },
  { match: /AI-extracted information is not verified|Tehisintellekti abil eraldatud teave/i, et: 'AI eraldatud teave ei ole kontrollitud tõend ega panga otsus.', en: 'AI-extracted information is not verified evidence or a bank decision.' },
  { match: /name on the document does not match|nimi ei ühti taotluse|identity mismatch/i, et: 'Dokumendil olev nimi ei ühti taotlusega. Enne jätkamist kontrolli isikusamasust.', en: 'The document name does not match the application. Check the identity before proceeding.' },
  { match: /Applicant identity could not|isikusamasust ei saanud/i, et: 'Taotleja isikusamasust ei saanud kinnitada. Sissetuleku muutmist ei soovitata.', en: 'Applicant identity could not be confirmed. No income change is recommended.' },
  { match: /Some fields are missing|Mõned väljad puuduvad/i, et: 'Mõni dokumendiväli puudub või ei ole usaldusväärselt tuvastatud.', en: 'Some document fields are missing or could not be reliably extracted.' },
  { match: /document type is not supported|dokumendiliiki ei saa/i, et: 'Seda dokumendiliiki ei saa automaatselt analüüsida.', en: 'This document type cannot be analyzed automatically.' },
  { match: /currency is missing or ambiguous|Valuuta tähistus puudub/i, et: 'Dokumendi valuuta on ebaselge; väärtusi ei võrreldud.', en: 'The document currency is ambiguous; values were not compared.' },
  { match: /income period is missing|Sissetuleku periood puudub/i, et: 'Sissetuleku periood on ebaselge; väärtusi ei võrreldud.', en: 'The income period is ambiguous; values were not compared.' },
  { match: /The document states a reliable monthly EUR amount|Dokumendil on esitatud usaldusväärne kuine euro summa/i, et: 'Dokumendi kuine eurosumma on usaldusväärselt tuvastatud. Vaata see enne muutmist üle.', en: 'A reliable monthly EUR amount was extracted. Review it before updating the application.' },
  { match: /net income|netosissetulek|income amount/i, et: 'Dokumendi sissetulekuandmed vajavad kontrollimist.', en: 'The document income information needs review.' },
]
export function localizeDocumentWarning(warning: string, locale: Locale): string {
  const incomeDifference = /(?:net income is|netosissetulek on taotluses märgitust)\s+([\d.,]+)\s+EUR\s+(lower|higher|väiksem|suurem)/i.exec(warning)
  if (incomeDifference) {
    const lower = /lower|väiksem/i.test(incomeDifference[2])
    const amount = incomeDifference[1]
    return locale === 'et'
      ? 'Dokumendis on kuine netosissetulek ' + amount + ' € ' +
        (lower ? 'väiksem' : 'suurem') + ' kui taotluses.'
      : 'The document monthly net income is €' + amount + ' ' +
        (lower ? 'lower' : 'higher') + ' than the application value.'
  }
  const rule = warningRules.find((item) => item.match.test(warning))
  return rule?.[locale] ?? (locale === 'et'
    ? 'Dokumendianalüüsi tulemus vajab käsitsi ülevaatamist.'
    : 'The document analysis result needs manual review.')
}
export function localizeBankCondition(condition: string, locale: Locale): string {
  const limit = /Requested loan period exceeds this bank's maximum of (\d+) years\./i.exec(condition)
  if (limit) return locale === 'et'
    ? 'Laenuperiood ületab selle näidispanga ülempiiri (' + limit[1] + ' aastat).'
    : 'The requested term exceeds this simulated bank maximum (' + limit[1] + ' years).'
  return locale === 'et'
    ? 'Näidispanga tingimus vajab kontrollimist enne pakkumise valimist.'
    : 'Review the simulated bank conditions before selecting an offer.'
}
