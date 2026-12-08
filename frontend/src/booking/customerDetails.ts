import type { TextKey } from '../shared/i18n'
import { normalizePhone } from '../shared/phone'

// The details form: its values, its rules (the same as the backend's CreateAppointmentCommandValidator)
// and the mapping from the API's field names to the form's fields.
// Personal data never goes into the URL: it lives in React state only.

export interface CustomerDetails {
  name: string
  phone: string
  email: string
  notes: string
}

export type DetailsField = keyof CustomerDetails

export type DetailsErrors = Partial<Record<DetailsField, TextKey>>

export const emptyDetails: CustomerDetails = { name: '', phone: '', email: '', notes: '' }

export const limits = { name: 150, email: 256, notes: 500 } as const

/** Returns an error (a text key) per invalid field; an empty object means valid. */
export function validateDetails(details: CustomerDetails): DetailsErrors {
  const errors: DetailsErrors = {}
  const name = details.name.trim()
  const phone = details.phone.trim()
  const email = details.email.trim()

  if (!name) errors.name = 'details.name.required'
  else if (name.length > limits.name) errors.name = 'details.name.tooLong'

  if (!phone) errors.phone = 'details.phone.required'
  else if (!normalizePhone(phone)) errors.phone = 'details.phone.invalid'

  // The backend (FluentValidation EmailAddress) wants text@text; we also refuse spaces.
  if (email && (!/^[^@\s]+@[^@\s]+$/.test(email) || email.length > limits.email)) errors.email = 'details.email.invalid'

  if (details.notes.length > limits.notes) errors.notes = 'details.notes.tooLong'
  return errors
}

export function hasErrors(errors: DetailsErrors): boolean {
  return Object.keys(errors).length > 0
}

/** ProblemDetails field names (the request body's, camelCase) -> form fields. */
const apiFieldNames: Record<string, DetailsField> = {
  customerName: 'name',
  customerPhone: 'phone',
  customerEmail: 'email',
  notes: 'notes',
}

/** Our own sq/en message per field (the server's messages are English only). */
const serverErrorText: Record<DetailsField, TextKey> = {
  name: 'details.name.required',
  phone: 'details.phone.invalid',
  email: 'details.email.invalid',
  notes: 'details.notes.tooLong',
}

/** Field errors from a 400 response -> form errors. Fields the form does not have are left out. */
export function detailsErrorsFromApi(fieldErrors: Record<string, string[]>): DetailsErrors {
  const errors: DetailsErrors = {}
  for (const apiName of Object.keys(fieldErrors)) {
    const field = apiFieldNames[apiName]
    if (field) errors[field] = serverErrorText[field]
  }
  return errors
}
