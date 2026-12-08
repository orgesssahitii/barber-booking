// The calendar's layout maths, kept free of React so it can be unit-tested.
//
// The day view is ONE CSS grid:
//   - columns: a time gutter, then one column per staff member (or per day in the week view);
//   - rows:    a header row, then one row per 5 minutes of the visible window.
// Something from 10:00 to 10:35 in a window that starts at 08:00 begins (600 - 480) / 5 = 24 rows below
// the window's start, so on grid row 24 + 2 (grid lines count from 1, and row 1 is the header), and spans
// 35 / 5 = 7 rows. The browser then does all the pixel work: with a row height of 0.5rem, an hour is
// 6rem tall wherever it is, and nothing is measured in JavaScript (except to turn a click into a time).
// Appointments, breaks and time off are all just grid items placed on those lines; items in the same
// cells overlap, which CSS grid allows when the position is given explicitly.

import type { IsoDate } from '../shared/dates'

export const ROW_MINUTES = 5
const DAY_MINUTES = 24 * 60

/** Minutes after local midnight; end > start. */
export interface Interval {
  start: number
  end: number
}

/** "09:30" or "09:30:00" -> 570 */
export function minutesOf(time: string): number {
  return Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5))
}

/** 570 -> "09:30" */
export function timeOf(minutes: number): string {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
}

/**
 * The part of a server time range ("2027-06-08T10:00:00+02:00" ...) that falls on a date, in minutes.
 * Time off can last several days: on a middle day it covers the whole day. Null if not on that date.
 */
export function intervalOn(date: IsoDate, startLocal: string, endLocal: string): Interval | null {
  const startDate = startLocal.slice(0, 10)
  const endDate = endLocal.slice(0, 10)
  if (startDate > date || endDate < date) return null
  const start = startDate < date ? 0 : minutesOf(startLocal.slice(11, 16))
  const end = endDate > date ? DAY_MINUTES : minutesOf(endLocal.slice(11, 16))
  return end > start ? { start, end } : null
}

/**
 * The hours to draw: from the earliest to the latest thing that day (opening hours, shifts, bookings),
 * widened to whole hours so the hour lines sit on the grid. A closed day with nothing on it shows 08–20.
 */
export function dayWindow(intervals: Interval[], fallback: Interval = { start: 8 * 60, end: 20 * 60 }): Interval {
  if (intervals.length === 0) return fallback
  const start = Math.min(...intervals.map((i) => i.start))
  const end = Math.max(...intervals.map((i) => i.end))
  return { start: Math.floor(start / 60) * 60, end: Math.min(DAY_MINUTES, Math.ceil(end / 60) * 60) }
}

export function rowCount(window: Interval): number {
  return (window.end - window.start) / ROW_MINUTES
}

/** Grid row placement (header = row 1). Clipped to the window; null when completely outside it. */
export function gridRows(interval: Interval, window: Interval): { row: number; span: number } | null {
  const start = Math.max(interval.start, window.start)
  const end = Math.min(interval.end, window.end)
  if (end <= start) return null
  const first = Math.floor((start - window.start) / ROW_MINUTES)
  const last = Math.ceil((end - window.start) / ROW_MINUTES)
  return { row: first + 2, span: Math.max(1, last - first) }
}

/** The CSS value for grid-row: "26 / span 7". */
export function gridRowValue(placement: { row: number; span: number }): string {
  return `${placement.row} / span ${placement.span}`
}

/** The gaps between shifts inside the window (drawn grey: "not working"). Shifts may be unsorted. */
export function gapsBetween(shifts: Interval[], window: Interval): Interval[] {
  const sorted = [...shifts].sort((a, b) => a.start - b.start)
  const gaps: Interval[] = []
  let cursor = window.start
  for (const shift of sorted) {
    if (shift.start > cursor) gaps.push({ start: cursor, end: Math.min(shift.start, window.end) })
    cursor = Math.max(cursor, shift.end)
  }
  if (cursor < window.end) gaps.push({ start: cursor, end: window.end })
  return gaps.filter((g) => g.end > g.start)
}

/**
 * Side-by-side lanes for overlapping items (week view: several staff in one day column). Items that
 * overlap each other, directly or through a chain, form a cluster; each item takes the first lane that is
 * free at its start, and every item of a cluster gets the cluster's lane count, so widths line up.
 */
export function assignLanes<T extends Interval>(items: T[]): { item: T; lane: number; lanes: number }[] {
  const sorted = [...items].sort((a, b) => a.start - b.start || b.end - a.end)
  const result: { item: T; lane: number; lanes: number }[] = []
  let cluster: { item: T; lane: number; lanes: number }[] = []
  let laneEnds: number[] = []
  let clusterEnd = -1

  const closeCluster = () => {
    for (const entry of cluster) entry.lanes = laneEnds.length
    result.push(...cluster)
    cluster = []
    laneEnds = []
  }

  for (const item of sorted) {
    if (item.start >= clusterEnd) closeCluster()
    let lane = laneEnds.findIndex((end) => end <= item.start)
    if (lane === -1) {
      lane = laneEnds.length
      laneEnds.push(item.end)
    } else {
      laneEnds[lane] = item.end
    }
    cluster.push({ item, lane, lanes: 0 })
    clusterEnd = Math.max(clusterEnd, item.end)
  }
  closeCluster()
  return result
}

/**
 * A click in a column -> the time under the pointer, rounded down to the shop's slot interval (so a
 * click anywhere in the 10:00–10:15 band means 10:00).
 */
export function minuteAtOffset(offsetY: number, height: number, window: Interval, step: number): number {
  const fraction = Math.min(Math.max(offsetY / height, 0), 0.9999)
  const minutes = window.start + fraction * (window.end - window.start)
  return Math.floor(minutes / step) * step
}
