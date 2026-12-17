import type { Locale } from '../i18n'

/** Localize the display label only; scenario/backend values stay in Estonian. */
const PROPERTY_TYPE_LABELS: Record<string, { et: string; en: string }> = {
  Korter: { et: 'Korter', en: 'Apartment' },
  Maja: { et: 'Maja', en: 'House' },
  Ridaelamu: { et: 'Ridaelamu', en: 'Terraced house' },
  Krunt: { et: 'Krunt', en: 'Plot' },
}

export function localizePropertyType(value: string, locale: Locale): string {
  return PROPERTY_TYPE_LABELS[value]?.[locale] ?? value
}
