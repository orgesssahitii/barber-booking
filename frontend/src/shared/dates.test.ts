import { describe, expect, it } from 'vitest'
import { addDays, dateRange, dayOfWeek, dayPartOf, isIsoDate, todayInTimeZone, wallClockTime } from './dates'

describe('dates', () => {
  it("uses the shop's calendar date, not the visitor's", () => {
    // 23:30 UTC on 7 June is already 8 June in Prishtina (UTC+2 in summer)...
    const lateEvening = new Date('2027-06-07T23:30:00Z')
    expect(todayInTimeZone('Europe/Belgrade', lateEvening)).toBe('2027-06-08')
    // ...but still 7 June in New York.
    expect(todayInTimeZone('America/New_York', lateEvening)).toBe('2027-06-07')
  })

  it('adds days across month ends and daylight-saving changes', () => {
    expect(addDays('2027-06-30', 1)).toBe('2027-07-01')
    expect(addDays('2026-03-28', 1)).toBe('2026-03-29') // clocks go forward in Europe
    expect(addDays('2026-10-25', 1)).toBe('2026-10-26') // clocks go back
    expect(dateRange('2027-06-07', 3)).toEqual(['2027-06-07', '2027-06-08', '2027-06-09'])
  })

  it('knows the day of the week', () => {
    expect(dayOfWeek('2027-06-07')).toBe('Monday')
    expect(dayOfWeek('2027-06-13')).toBe('Sunday')
  })

  it('validates yyyy-MM-dd strings', () => {
    expect(isIsoDate('2027-06-07')).toBe(true)
    expect(isIsoDate('2027-6-7')).toBe(false)
    expect(isIsoDate('2027-13-40')).toBe(false)
    expect(isIsoDate(null)).toBe(false)
  })

  it("takes the time from the server's local text without converting it", () => {
    expect(wallClockTime('2027-06-08T09:15:00+02:00')).toBe('09:15')
  })

  it('splits the day into morning, afternoon and evening', () => {
    expect(dayPartOf('11:45')).toBe('morning')
    expect(dayPartOf('12:00')).toBe('afternoon')
    expect(dayPartOf('16:59')).toBe('afternoon')
    expect(dayPartOf('17:00')).toBe('evening')
  })
})
