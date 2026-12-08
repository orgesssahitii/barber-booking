import { describe, expect, it } from 'vitest'
import { detailsErrorsFromApi, emptyDetails, hasErrors, validateDetails } from './customerDetails'

const valid = { name: 'Arta Krasniqi', phone: '044 123 456', email: '', notes: '' }

describe('validateDetails', () => {
  it('accepts a name and a phone number; email and notes are optional', () => {
    expect(validateDetails(valid)).toEqual({})
    expect(validateDetails({ ...valid, email: 'arta@example.com', notes: 'First visit' })).toEqual({})
  })

  it('requires name and phone', () => {
    expect(validateDetails(emptyDetails)).toEqual({
      name: 'details.name.required',
      phone: 'details.phone.required',
    })
    expect(validateDetails({ ...valid, name: '   ' }).name).toBe('details.name.required')
  })

  it('rejects a phone number the server would reject', () => {
    expect(validateDetails({ ...valid, phone: '044 123 45' }).phone).toBe('details.phone.invalid')
  })

  it('rejects malformed email addresses', () => {
    expect(validateDetails({ ...valid, email: 'arta' }).email).toBe('details.email.invalid')
    expect(validateDetails({ ...valid, email: 'arta @example.com' }).email).toBe('details.email.invalid')
    expect(validateDetails({ ...valid, email: 'a@b@c' }).email).toBe('details.email.invalid')
  })

  it('enforces the length limits', () => {
    expect(validateDetails({ ...valid, name: 'a'.repeat(151) }).name).toBe('details.name.tooLong')
    expect(validateDetails({ ...valid, notes: 'a'.repeat(501) }).notes).toBe('details.notes.tooLong')
    expect(hasErrors(validateDetails({ ...valid, notes: 'a'.repeat(500) }))).toBe(false)
  })
})

describe('detailsErrorsFromApi', () => {
  it('maps the API field names to form fields and drops the others', () => {
    expect(
      detailsErrorsFromApi({
        customerName: ['Name is required.'],
        customerPhone: ['Not a valid phone number.'],
        customerEmail: ['Not a valid email.'],
        notes: ['Too long.'],
        serviceId: ['Unknown service.'],
      }),
    ).toEqual({
      name: 'details.name.required',
      phone: 'details.phone.invalid',
      email: 'details.email.invalid',
      notes: 'details.notes.tooLong',
    })
  })

  it('returns no errors when none concern the form', () => {
    expect(hasErrors(detailsErrorsFromApi({ startLocal: ['In the past.'] }))).toBe(false)
  })
})
