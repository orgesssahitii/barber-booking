// "Add to calendar": an iCalendar (.ics) file made in the browser. Every calendar app (Google, Apple,
// Outlook) imports it. Format: RFC 5545 - CRLF line breaks, lines of at most 75 bytes, special characters
// escaped, times in UTC ("20270608T080000Z") so no time-zone definitions are needed.

export interface CalendarEvent {
  /** Stable id, so importing twice updates the event instead of duplicating it. */
  uid: string
  title: string
  /** With offset, e.g. "2027-06-08T10:00:00+02:00": an exact moment, safe to convert to UTC. */
  start: string
  end: string
  location?: string | null
  description?: string | null
  url?: string | null
}

export function buildIcs(event: CalendarEvent, now: Date = new Date()): string {
  const lines = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//BarberBooking//Booking//EN',
    'CALSCALE:GREGORIAN',
    'METHOD:PUBLISH',
    'BEGIN:VEVENT',
    `UID:${escapeText(event.uid)}`,
    `DTSTAMP:${utcStamp(now)}`,
    `DTSTART:${utcStamp(new Date(event.start))}`,
    `DTEND:${utcStamp(new Date(event.end))}`,
    `SUMMARY:${escapeText(event.title)}`,
    ...(event.location ? [`LOCATION:${escapeText(event.location)}`] : []),
    ...(event.description ? [`DESCRIPTION:${escapeText(event.description)}`] : []),
    ...(event.url ? [`URL:${event.url}`] : []),
    'END:VEVENT',
    'END:VCALENDAR',
  ]
  return lines.map(fold).join('\r\n') + '\r\n'
}

/** Offers the .ics as a download (no server round trip). */
export function downloadIcs(fileName: string, ics: string): void {
  const url = URL.createObjectURL(new Blob([ics], { type: 'text/calendar;charset=utf-8' }))
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  document.body.append(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(url)
}

/** 2027-06-08T08:00:00.000Z -> "20270608T080000Z" */
function utcStamp(date: Date): string {
  return date.toISOString().replace(/[-:]/g, '').replace(/\.\d{3}/, '')
}

/** Backslash, semicolon, comma and line breaks must be escaped in text values. */
function escapeText(text: string): string {
  return text.replace(/\\/g, '\\\\').replace(/;/g, '\\;').replace(/,/g, '\\,').replace(/\r?\n/g, '\\n')
}

/** Lines longer than 75 bytes continue on the next line, which starts with a space. */
function fold(line: string): string {
  const encoder = new TextEncoder()
  if (encoder.encode(line).length <= 75) return line
  const parts: string[] = []
  let current = ''
  for (const char of line) {
    // Continuation lines start with a space, which counts towards their 75 bytes.
    const limit = parts.length === 0 ? 75 : 74
    if (encoder.encode(current + char).length > limit) {
      parts.push(current)
      current = char
    } else {
      current += char
    }
  }
  parts.push(current)
  return parts.join('\r\n ')
}
