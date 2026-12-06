import { HelpCircle } from "lucide-react"

import type { Locale } from "../../i18n"

export const explainTopicLabel = (topic: string, locale: Locale) => {
  if (locale === "en") return topic

  const labels: Record<string, string> = {
    Euribor: "Euribor",

    margin: "marginaal",

    APR: "KKM",

    "monthly payment": "kuumakse",

    "interest rate": "intressimäär",

    "total repayment": "kogutagasimakse",

    "loan principal": "laenusumma",

    DSTI: "DSTI",

    LTV: "LTV",

    "down payment": "sissemakse",

    "loan term": "laenuperiood",

    "annuity vs equal principal": "annuiteet- ja võrdse põhiosaga graafik",

    "recommendation score": "soovituse tulemus",

    "total mortgage cost": "laenu kogukulu",
  }

  return labels[topic] ?? topic
}

export function ExplainButton({
  locale,
  topic,
  context,
  onExplain,
  buttonLabel,
  disabled = false,
  compact = false,
}: {
  locale: Locale

  topic: string

  context: string

  onExplain: (topic: string, context: string) => void

  buttonLabel?: string

  disabled?: boolean

  compact?: boolean
}) {
  const label = explainTopicLabel(topic, locale)

  return (
    <button
      type="button"
      disabled={disabled}
      title={locale === "en" ? `Explain ${label}` : `Selgita: ${label}`}
      aria-label={locale === "en" ? `Explain ${label}` : `Selgita: ${label}`}
      onClick={() => onExplain(topic, context)}
      className="inline-flex min-h-7 shrink-0 items-center gap-1 rounded-full border border-accent/25 bg-white px-2 py-1 text-[11px] font-medium text-accent-deep transition hover:border-accent hover:bg-accent-soft focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent disabled:cursor-not-allowed disabled:opacity-50"
    >
      <HelpCircle size={13} />
      {!compact && (buttonLabel ?? (locale === "en" ? "Explain" : "Selgita"))}
    </button>
  )
}
