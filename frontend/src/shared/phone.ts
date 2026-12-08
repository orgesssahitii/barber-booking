// The same rules as the backend's Domain/Customers/PhoneNumbers.TryNormalize, so the form rejects exactly
// what the server would reject, before sending. Keep the two in step (the tests list the same cases).
//
// Kosovo (+383) numbers have 8 national digits. Accepted: "044 123 456", "044-123-456",
// "+383 44 123 456", "00383 44 123 456", "+383 044 123 456", "44123456". Foreign numbers must start
// with + or 00. Returns E.164 ("+38344123456") or null when invalid.

const kosovo = '383'

export function normalizePhone(input: string): string | null {
  const text = input.trim()
  if (!text) return null

  const hasPlus = text.startsWith('+')
  if (!/^[\d\s\-./()]*$/.test(hasPlus ? text.slice(1) : text)) return null

  const digits = text.replace(/\D/g, '')
  let international: string

  if (hasPlus) international = digits
  else if (digits.startsWith('00')) international = digits.slice(2)
  else if (digits.length === 9 && digits.startsWith('0')) international = kosovo + digits.slice(1) // 044 123 456
  else if (digits.length === 11 && digits.startsWith(kosovo)) international = digits // 383 44 123 456
  else if (digits.length === 8 && !digits.startsWith('0')) international = kosovo + digits // 44 123 456
  else return null

  if (international.startsWith(kosovo)) {
    let national = international.slice(kosovo.length)
    if (national.length === 9 && national.startsWith('0')) national = national.slice(1) // +383 044 ...
    if (national.length !== 8 || national.startsWith('0')) return null
    return `+${kosovo}${national}`
  }

  // Other countries: E.164 allows at most 15 digits; no country code starts with 0.
  if (international.length < 8 || international.length > 15 || international.startsWith('0')) return null
  return `+${international}`
}
