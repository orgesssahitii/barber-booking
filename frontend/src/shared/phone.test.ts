import { describe, expect, it } from 'vitest'
import { normalizePhone } from './phone'

// The same cases as the backend's PhoneNumbersTests: both sides must agree on what is a valid number.
describe('normalizePhone', () => {
  it.each([
    ['044 123 456', '+38344123456'],
    ['044123456', '+38344123456'],
    ['044-123-456', '+38344123456'],
    ['044/123-456', '+38344123456'],
    ['+383 44 123 456', '+38344123456'],
    ['+38344123456', '+38344123456'],
    ['00383 44 123 456', '+38344123456'],
    ['+383 044 123 456', '+38344123456'],
    ['383 44 123 456', '+38344123456'],
    ['44 123 456', '+38344123456'],
    ['  049 555 666  ', '+38349555666'],
    ['038 123 456', '+38338123456'], // Prishtina landline
    ['+49 151 23456789', '+4915123456789'], // Germany
    ['0041 79 123 45 67', '+41791234567'], // Switzerland
  ])('accepts %s as %s', (input, expected) => {
    expect(normalizePhone(input)).toBe(expected)
  })

  it.each([
    '',
    '   ',
    '044 123 45', // too short
    '044 123 4567', // too long for a local number
    '+383 44 123 45', // 7 national digits
    '+383 44 123 4567', // 9 national digits
    'call me',
    '044 123 456 ext 2',
    '+0 123 456 789',
    '12345',
    '+44 12',
  ])('rejects "%s"', (input) => {
    expect(normalizePhone(input)).toBeNull()
  })
})
