import { ApiError, NetworkError } from '../api/client'
import type { PlacementConflict, PlacementWarning, SlotsResult } from '../api/staffTypes'
import { wallClockTime } from '../shared/dates'
import type { AdminTextKey } from './texts'

// Answers to a booking or a move, sorted into what the screen does with them:
//   409 booking.needs_confirmation -> list the soft rules broken, offer "book/move anyway"
//   409 booking.slot_taken         -> say why (overlap, time off), offer that day's free times
//   409 appointment.changed_*      -> someone else was quicker: reload and say so
//   400 with field errors          -> show them next to the fields
//   anything else                  -> one message

export type StaffFailure =
  | { kind: 'needsConfirmation'; warnings: PlacementWarning[] }
  | { kind: 'slotTaken'; conflicts: PlacementConflict[]; freeTimes: string[] }
  | { kind: 'changed' }
  | { kind: 'fields'; fields: Record<string, string[]> }
  | { kind: 'message'; key: AdminTextKey }

const messages: Record<string, AdminTextKey> = {
  'booking.busy': 'problem.busy',
  'appointment.not_started': 'problem.notStarted',
  'appointment.cancelled': 'problem.cancelled',
  'appointment.not_booked': 'problem.notBooked',
  'booking.start_in_past': 'problem.pastOrFar',
  'booking.start_too_far': 'problem.pastOrFar',
  'auth.forbidden': 'problem.forbidden',
}

export function describeStaffError(error: Error, staffId: number | null): StaffFailure {
  if (error instanceof NetworkError) return { kind: 'message', key: 'problem.network' }
  if (!(error instanceof ApiError)) return { kind: 'message', key: 'problem.generic' }
  const code = error.code ?? ''
  if (code === 'booking.needs_confirmation') {
    return { kind: 'needsConfirmation', warnings: (error.problem['warnings'] as PlacementWarning[] | undefined) ?? [] }
  }
  if (code === 'booking.slot_taken') {
    const slots = error.problem['availableSlots'] as SlotsResult | undefined
    const own = slots?.staff.find((s) => s.staffId === staffId)?.slots ?? slots?.slots ?? []
    return {
      kind: 'slotTaken',
      conflicts: (error.problem['conflicts'] as PlacementConflict[] | undefined) ?? [],
      freeTimes: own.map((s) => wallClockTime(s.startLocal)),
    }
  }
  if (code === 'appointment.changed_concurrently') return { kind: 'changed' }
  const key = messages[code]
  if (key) return { kind: 'message', key }
  if (error.status === 400 && Object.keys(error.fieldErrors).length > 0) {
    // Dates out of range come as a field error on startLocal, with their own code.
    return { kind: 'fields', fields: error.fieldErrors }
  }
  return { kind: 'message', key: 'problem.generic' }
}


let failureCounter = 0
const failureIds = new WeakMap<StaffFailure, number>()

/** A key that is new for every answer (even the same one twice), so the alert takes focus again. */
export function failureKey(failure: StaffFailure): number {
  let id = failureIds.get(failure)
  if (id === undefined) {
    id = ++failureCounter
    failureIds.set(failure, id)
  }
  return id
}
