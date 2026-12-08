import { describe, expect, it } from 'vitest'
import { buildIcs } from './ics'

const now = new Date('2027-06-07T06:00:00Z')

const event = {
  uid: 'appointment-42@olluri-hair',
  title: 'Prerje flokësh · Olluri Hair',
  start: '2027-06-08T10:00:00+02:00',
  end: '2027-06-08T10:30:00+02:00',
}

describe('buildIcs', () => {
  it('writes a single event with UTC times and CRLF line breaks', () => {
    const ics = buildIcs(event, now)
    const lines = ics.split('\r\n')

    expect(lines[0]).toBe('BEGIN:VCALENDAR')
    expect(lines).toContain('UID:appointment-42@olluri-hair')
    expect(lines).toContain('DTSTAMP:20270607T060000Z')
    expect(lines).toContain('DTSTART:20270608T080000Z')
    expect(lines).toContain('DTEND:20270608T083000Z')
    expect(lines).toContain('SUMMARY:Prerje flokësh · Olluri Hair')
    expect(ics.endsWith('END:VEVENT\r\nEND:VCALENDAR\r\n')).toBe(true)
    // No bare LF anywhere.
    expect(ics.replace(/\r\n/g, '')).not.toContain('\n')
  })

  it('leaves out empty optional fields', () => {
    const ics = buildIcs({ ...event, location: null, description: '', url: null }, now)
    expect(ics).not.toContain('LOCATION')
    expect(ics).not.toContain('DESCRIPTION')
    expect(ics).not.toContain('URL')
  })

  it('escapes commas, semicolons, backslashes and line breaks', () => {
    const ics = buildIcs({ ...event, location: 'Rr. Agim Ramadani 15, Prishtinë', description: 'a;b\\c\nd' }, now)
    expect(ics).toContain('LOCATION:Rr. Agim Ramadani 15\\, Prishtinë')
    expect(ics).toContain('DESCRIPTION:a\\;b\\\\c\\nd')
  })

  it('folds lines longer than 75 bytes, counting multi-byte characters', () => {
    const ics = buildIcs({ ...event, description: 'ë'.repeat(100) }, now)
    const encoder = new TextEncoder()
    for (const line of ics.split('\r\n')) expect(encoder.encode(line).length).toBeLessThanOrEqual(75)
    // Unfolding (remove CRLF + space) gives the original line back.
    expect(ics.replace(/\r\n /g, '')).toContain(`DESCRIPTION:${'ë'.repeat(100)}`)
  })
})
