import { describe, expect, it } from 'vitest'
import { formatDayParts, formatDuration, formatLongDate, formatPrice, phoneHref } from './format'

describe('format', () => {
  it('formats prices like the website: whole euros without decimals', () => {
    expect(formatPrice('sq', 8)).toBe('8 €')
    expect(formatPrice('sq', 8.5)).toBe('8,50 €')
    expect(formatPrice('en', 8)).toBe('€8')
    expect(formatPrice('en', 8.5)).toBe('€8.50')
  })

  it('formats durations in both languages', () => {
    expect(formatDuration('sq', 30)).toBe('30 min')
    expect(formatDuration('sq', 90)).toBe('1 orë 30 min')
    expect(formatDuration('en', 120)).toBe('2 h')
  })

  it('formats dates in both languages without shifting the day', () => {
    expect(formatLongDate('en', '2027-06-08')).toBe('Tuesday 8 June')
    expect(formatLongDate('sq', '2027-06-08')).toBe('E martë, 8 qershor')
    expect(formatDayParts('sq', '2027-06-07')).toEqual({ weekday: 'Hën', day: '7', month: 'qer' })
    expect(formatDayParts('en', '2027-06-07')).toEqual({ weekday: 'Mon', day: '7', month: 'Jun' })
  })

  it('builds a tel: link', () => {
    expect(phoneHref('+383 44 000 000')).toBe('tel:+38344000000')
  })
})
