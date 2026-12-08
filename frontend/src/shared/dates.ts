import type { DayOfWeekName } from '../api/types'

// Dates in the booking flow are the SHOP's calendar dates ("yyyy-MM-dd" strings), not the visitor's.
// Someone booking from abroad must see the shop's "today" and the shop's clock times. So:
//  - "today" is computed in the shop's time zone (Intl does the conversion);
//  - date arithmetic is done on UTC midnight, where no daylight-saving jumps can shift a day;
//  - times are taken from the server's startLocal text ("...T10:00:00+02:00" -> "10:00") and never
//    converted with the browser's time zone.

/** "yyyy-MM-dd" */
export type IsoDate = string

const isoDatePattern = /^\d{4}-\d{2}-\d{2}$/

export function isIsoDate(value: string | null | undefined): value is IsoDate {
  return !!value && isoDatePattern.test(value) && !Number.isNaN(toUtcDate(value).getTime())
}

/** The shop's current calendar date. */
export function todayInTimeZone(timeZone: string, now: Date = new Date()): IsoDate {
  const parts = new Intl.DateTimeFormat('en-GB', { timeZone, year: 'numeric', month: '2-digit', day: '2-digit' })
    .formatToParts(now)
  const get = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)?.value ?? ''
  return `${get('year')}-${get('month')}-${get('day')}`
}

/** The date as midnight UTC: a stable point for arithmetic and formatting (format with timeZone "UTC"). */
export function toUtcDate(date: IsoDate): Date {
  return new Date(`${date}T00:00:00Z`)
}

export function addDays(date: IsoDate, days: number): IsoDate {
  const d = toUtcDate(date)
  d.setUTCDate(d.getUTCDate() + days)
  return d.toISOString().slice(0, 10)
}

/** [start, start+1, ... ] count days. */
export function dateRange(start: IsoDate, count: number): IsoDate[] {
  return Array.from({ length: count }, (_, i) => addDays(start, i))
}

const dayNames: DayOfWeekName[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

export function dayOfWeek(date: IsoDate): DayOfWeekName {
  return dayNames[toUtcDate(date).getUTCDay()] ?? 'Sunday'
}

/** "2027-06-08T10:00:00+02:00" -> "10:00" (the shop's wall-clock time, as the server wrote it). */
export function wallClockTime(startLocal: string): string {
  return startLocal.slice(11, 16)
}

export type DayPart = 'morning' | 'afternoon' | 'evening'

/** Morning before 12:00, afternoon 12:00–16:59, evening from 17:00. */
export function dayPartOf(time: string): DayPart {
  const hour = Number(time.slice(0, 2))
  if (hour < 12) return 'morning'
  if (hour < 17) return 'afternoon'
  return 'evening'
}

/** The shop's current date and wall-clock minutes since midnight (for "now" lines and "has it started?"). */
export function nowInTimeZone(timeZone: string, now: Date = new Date()): { date: IsoDate; minutes: number } {
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(now)
  const get = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)?.value ?? '0'
  return {
    date: `${get('year')}-${get('month')}-${get('day')}`,
    minutes: Number(get('hour')) * 60 + Number(get('minute')),
  }
}

/** The Monday of the date's week (the shop's weeks start on Monday). */
export function startOfWeek(date: IsoDate): IsoDate {
  const day = toUtcDate(date).getUTCDay() // 0 = Sunday
  return addDays(date, day === 0 ? -6 : 1 - day)
}
