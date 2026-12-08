import { describe, expect, it } from 'vitest'
import {
  assignLanes, dayWindow, gapsBetween, gridRows, intervalOn, minuteAtOffset, minutesOf, rowCount, timeOf,
} from './calendarLayout'

describe('calendar layout maths', () => {
  it('converts times and minutes both ways', () => {
    expect(minutesOf('09:30')).toBe(570)
    expect(minutesOf('18:00:00')).toBe(1080)
    expect(timeOf(570)).toBe('09:30')
    expect(timeOf(5)).toBe('00:05')
  })

  it('takes the part of a range that falls on a date', () => {
    expect(intervalOn('2027-06-08', '2027-06-08T10:00:00+02:00', '2027-06-08T10:35:00+02:00')).toEqual({ start: 600, end: 635 })
    // time off over three days: whole middle day, open-ended first and last day
    expect(intervalOn('2027-06-08', '2027-06-07T14:00:00+02:00', '2027-06-09T12:00:00+02:00')).toEqual({ start: 0, end: 1440 })
    expect(intervalOn('2027-06-07', '2027-06-07T14:00:00+02:00', '2027-06-09T12:00:00+02:00')).toEqual({ start: 840, end: 1440 })
    expect(intervalOn('2027-06-09', '2027-06-07T14:00:00+02:00', '2027-06-09T12:00:00+02:00')).toEqual({ start: 0, end: 720 })
    expect(intervalOn('2027-06-10', '2027-06-08T10:00:00+02:00', '2027-06-08T11:00:00+02:00')).toBeNull()
  })

  it('widens the window to whole hours and falls back on empty days', () => {
    expect(dayWindow([{ start: 9 * 60, end: 13 * 60 }, { start: 14 * 60 + 30, end: 18 * 60 + 10 }])).toEqual({ start: 540, end: 1140 })
    expect(dayWindow([])).toEqual({ start: 480, end: 1200 })
  })

  it('places an interval on 5-minute rows below the header', () => {
    const window = { start: 480, end: 1200 } // 08:00–20:00
    expect(rowCount(window)).toBe(144)
    expect(gridRows({ start: 600, end: 635 }, window)).toEqual({ row: 26, span: 7 }) // 10:00–10:35
    expect(gridRows({ start: 480, end: 490 }, window)).toEqual({ row: 2, span: 2 })
    expect(gridRows({ start: 603, end: 604 }, window)).toEqual({ row: 26, span: 1 }) // odd minutes still visible
    expect(gridRows({ start: 400, end: 500 }, window)).toEqual({ row: 2, span: 4 }) // clipped
    expect(gridRows({ start: 1300, end: 1400 }, window)).toBeNull()
  })

  it('finds the gaps around shifts', () => {
    const window = { start: 480, end: 1200 }
    expect(gapsBetween([{ start: 840, end: 1080 }, { start: 540, end: 780 }], window)).toEqual([
      { start: 480, end: 540 }, { start: 780, end: 840 }, { start: 1080, end: 1200 },
    ])
    expect(gapsBetween([], window)).toEqual([window])
  })

  it('puts overlapping items side by side and lone items full width', () => {
    const a = { id: 'a', start: 600, end: 660 }
    const b = { id: 'b', start: 630, end: 690 }
    const c = { id: 'c', start: 660, end: 720 } // touches a's end: reuses lane 0
    const d = { id: 'd', start: 800, end: 830 }
    const lanes = Object.fromEntries(assignLanes([d, c, b, a]).map((l) => [l.item.id, [l.lane, l.lanes]]))
    expect(lanes).toEqual({ a: [0, 2], b: [1, 2], c: [0, 2], d: [0, 1] })
  })

  it('turns a click into a time on the slot grid', () => {
    const window = { start: 480, end: 1200 }
    expect(minuteAtOffset(0, 720, window, 15)).toBe(480)
    expect(minuteAtOffset(125, 720, window, 15)).toBe(600) // 08:00 + 125 min = 10:05 -> 10:00
    expect(minuteAtOffset(800, 720, window, 15)).toBe(1185) // below the grid: last slot
  })
})
