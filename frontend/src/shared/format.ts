import { toUtcDate, wallClockTime, type IsoDate } from './dates'
import type { Language } from './mountConfig'

// Display formats per language. English uses the browser's built-in Intl API. Albanian is written out
// here: browsers do not reliably ship Albanian locale data (Chromium-based ones fall back to English
// "WED"/"DEC" and "€8"), so we cannot rely on Intl for it.
// Prices follow the website: whole euros without decimals ("8 €" in Albanian, "€8" in English).

export function formatPrice(language: Language, amount: number): string {
  const whole = Number.isInteger(amount)
  if (language === 'sq') return `${whole ? String(amount) : amount.toFixed(2).replace('.', ',')} €`
  return new Intl.NumberFormat('en-GB', {
    style: 'currency',
    currency: 'EUR',
    minimumFractionDigits: whole ? 0 : 2,
    maximumFractionDigits: whole ? 0 : 2,
  }).format(amount)
}

const hourWord: Record<Language, string> = { sq: 'orë', en: 'h' }

/** "30 min", "1 orë 30 min" / "1 h 30 min" (same as the website). */
export function formatDuration(language: Language, minutes: number): string {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  if (h === 0) return `${m} min`
  if (m === 0) return `${h} ${hourWord[language]}`
  return `${h} ${hourWord[language]} ${m} min`
}

// Albanian names, Sunday first (as Date.getUTCDay() counts) and January first.
const sqWeekdays = ['e diel', 'e hënë', 'e martë', 'e mërkurë', 'e enjte', 'e premte', 'e shtunë']
const sqWeekdaysShort = ['Die', 'Hën', 'Mar', 'Mër', 'Enj', 'Pre', 'Sht']
const sqMonths = ['janar', 'shkurt', 'mars', 'prill', 'maj', 'qershor', 'korrik', 'gusht', 'shtator', 'tetor', 'nëntor', 'dhjetor']
const sqMonthsShort = ['jan', 'shk', 'mar', 'pri', 'maj', 'qer', 'kor', 'gus', 'sht', 'tet', 'nën', 'dhj']

function formatEnglish(date: IsoDate, options: Intl.DateTimeFormatOptions): string {
  // The date is midnight UTC, so format it in UTC: the visitor's own time zone must not shift the day.
  return new Intl.DateTimeFormat('en-GB', { ...options, timeZone: 'UTC' }).format(toUtcDate(date))
}

function capitalise(text: string): string {
  return text.charAt(0).toLocaleUpperCase() + text.slice(1)
}

/** Parts for a day button in the date strip: "Hën" / "8" / "qer", "Mon" / "8" / "Jun". */
export function formatDayParts(language: Language, date: IsoDate) {
  const d = toUtcDate(date)
  if (language === 'sq') {
    return {
      weekday: sqWeekdaysShort[d.getUTCDay()] ?? '',
      day: String(d.getUTCDate()),
      month: sqMonthsShort[d.getUTCMonth()] ?? '',
    }
  }
  return {
    weekday: formatEnglish(date, { weekday: 'short' }),
    day: String(d.getUTCDate()),
    month: formatEnglish(date, { month: 'short' }),
  }
}

/** "E martë, 8 qershor" / "Tuesday 8 June" */
export function formatLongDate(language: Language, date: IsoDate): string {
  if (language === 'sq') {
    const d = toUtcDate(date)
    return capitalise(`${sqWeekdays[d.getUTCDay()] ?? ''}, ${d.getUTCDate()} ${sqMonths[d.getUTCMonth()] ?? ''}`)
  }
  return formatEnglish(date, { weekday: 'long', day: 'numeric', month: 'long' })
}

/** "+383 44 123 456" -> "tel:+38344123456" */
export function phoneHref(phone: string): string {
  return `tel:${phone.replace(/[^\d+]/g, '')}`
}

/** A server time with offset ("2027-06-08T10:00:00+02:00") as "E martë, 8 qershor · 10:00" (shop wall clock). */
export function formatWhen(language: Language, local: string): string {
  return `${formatLongDate(language, local.slice(0, 10))} · ${wallClockTime(local)}`
}