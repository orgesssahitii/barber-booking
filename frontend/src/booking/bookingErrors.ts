import { ApiError, NetworkError } from '../api/client'
import type { SlotsResult } from '../api/types'

// Errors of the two requests that take a time slot: a new booking (summary step) and moving one
// (manage page). Both answer 409 "booking.slot_taken" with the day's free times, 400 on startLocal for
// a time that can no longer be booked, 429 when rate limited.
/** What went wrong, decided from the error (see the cases in describeError). */
export type Failure =
  | { kind: 'slotTaken'; slots: SlotsResult | null }
  | { kind: 'time' } // 400 on startLocal: in the past, too far ahead...
  | { kind: 'rateLimited' }
  | { kind: 'network' }
  | { kind: 'generic' }

export function availableSlotsOf(error: ApiError): SlotsResult | null {
  const slots = error.problem['availableSlots']
  return slots && typeof slots === 'object' && 'slots' in slots ? (slots as SlotsResult) : null
}

export function describeError(error: Error): Failure {
  if (error instanceof NetworkError) return { kind: 'network' }
  if (!(error instanceof ApiError)) return { kind: 'generic' }
  if (error.status === 409 && error.code === 'booking.slot_taken') return { kind: 'slotTaken', slots: availableSlotsOf(error) }
  if (error.status === 429) return { kind: 'rateLimited' }
  if (error.status === 400 && 'startLocal' in error.fieldErrors) return { kind: 'time' }
  return { kind: 'generic' }
}
