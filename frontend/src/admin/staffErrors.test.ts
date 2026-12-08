import { describe, expect, it } from 'vitest'
import { ApiError, NetworkError } from '../api/client'
import { describeStaffError } from './staffErrors'
import { retryDelay } from './liveUpdates'

const conflict = (problem: Record<string, unknown>) => new ApiError(409, { status: 409, ...problem })

describe('describeStaffError', () => {
  it('asks for confirmation with the broken rules', () => {
    expect(describeStaffError(conflict({ code: 'booking.needs_confirmation', warnings: ['lead_time'] }), 1))
      .toEqual({ kind: 'needsConfirmation', warnings: ['lead_time'] })
  })

  it('offers the staff member\'s own free times when the slot is taken', () => {
    const availableSlots = {
      staff: [
        { staffId: 1, slots: [{ startLocal: '2027-06-08T10:15:00+02:00' }] },
        { staffId: 2, slots: [{ startLocal: '2027-06-08T12:00:00+02:00' }] },
      ],
      slots: [],
    }
    expect(describeStaffError(conflict({ code: 'booking.slot_taken', conflicts: ['time_off'], availableSlots }), 2))
      .toEqual({ kind: 'slotTaken', conflicts: ['time_off'], freeTimes: ['12:00'] })
  })

  it('sorts the other answers', () => {
    expect(describeStaffError(conflict({ code: 'appointment.changed_concurrently' }), 1)).toEqual({ kind: 'changed' })
    expect(describeStaffError(conflict({ code: 'appointment.not_started' }), 1)).toEqual({ kind: 'message', key: 'problem.notStarted' })
    expect(describeStaffError(new ApiError(400, { code: 'booking.invalid_request', errors: { staffId: ['No'] } }), 1))
      .toEqual({ kind: 'fields', fields: { staffId: ['No'] } })
    expect(describeStaffError(new NetworkError(new TypeError()), 1)).toEqual({ kind: 'message', key: 'problem.network' })
  })
})

describe('live connection retries', () => {
  it('waits longer each time, then every 30 seconds for ever', () => {
    expect([0, 1, 2, 3, 4, 50].map(retryDelay)).toEqual([0, 2000, 5000, 10000, 30000, 30000])
  })
})
