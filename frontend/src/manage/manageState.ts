import { ApiError } from '../api/client'
import type { AppointmentDetails, PublicShop, Service } from '../api/types'
import { anyStaff, bookableDates, isOpenOn } from '../booking/bookingState'
import { isIsoDate, type IsoDate } from '../shared/dates'
import type { TextKey } from '../shared/i18n'

// The manage page, like the booking flow, keeps "where am I" in the query string:
//   (nothing)                          -> the booking itself
//   ?change=1[&staff=any]&date=…       -> choosing a new time
//   ?change=1[&staff=any]&date=…&time=… -> confirming the new time
// So the browser's Back button and a refresh behave as expected. Nothing personal goes into the URL.

export const changeParams = ['change', 'staff', 'date', 'time'] as const
export type ChangeParam = (typeof changeParams)[number]
export type ChangeChanges = Partial<Record<ChangeParam, string | null>>

export type ManageView = 'overview' | 'pickTime' | 'confirmChange'

export interface ChangeSelection {
  view: ManageView
  /** The stylist the new time is for; null = anyone available. */
  staffId: number | null
  date: IsoDate | null
  time: string | null
}

const timePattern = /^([01]\d|2[0-3]):[0-5]\d$/

/** The booked service as the shop offers it online, or null when it is no longer bookable online. */
export function findService(shop: PublicShop, serviceId: number): Service | null {
  for (const department of shop.departments) {
    const service = department.services.find((s) => s.id === serviceId)
    if (service) return service
  }
  return null
}

/** True once the appointment is over ("…+01:00" is an exact moment, so comparing with now is safe). */
export function hasEnded(endLocal: string, now: number = Date.now()): boolean {
  return Date.parse(endLocal) <= now
}

/** Whether the current stylist still offers the service (else only "anyone available" is possible). */
export function canKeepStaff(service: Service, appointment: AppointmentDetails): boolean {
  return service.staffIds.includes(appointment.staffId)
}

/**
 * Reads the URL. Changing is only possible when the server says so (canChange) and the service is still
 * offered online; otherwise the change parameters are ignored and the booking is shown.
 */
export function resolveChange(
  params: URLSearchParams,
  shop: PublicShop,
  today: IsoDate,
  appointment: AppointmentDetails,
  service: Service | null,
): ChangeSelection {
  if (params.get('change') !== '1' || !appointment.canChange || !service) {
    return { view: 'overview', staffId: appointment.staffId, date: null, time: null }
  }

  const staffId = params.get('staff') === anyStaff || !canKeepStaff(service, appointment) ? null : appointment.staffId

  const rawDate = params.get('date')
  const date =
    rawDate && isIsoDate(rawDate) && bookableDates(today).includes(rawDate) && isOpenOn(shop, rawDate) ? rawDate : null

  const rawTime = params.get('time')
  const time = date && rawTime && timePattern.test(rawTime) ? rawTime : null

  return { view: time ? 'confirmChange' : 'pickTime', staffId, date, time }
}

/** Sets parameters; changing one clears those after it (another stylist -> pick the day and time again). */
export function applyChange(params: URLSearchParams, changes: ChangeChanges): URLSearchParams {
  const next = new URLSearchParams(params)
  let clearing = false
  for (const name of changeParams) {
    if (name in changes) {
      const value = changes[name]
      if (value === null || value === undefined) next.delete(name)
      else next.set(name, value)
      clearing = true
    } else if (clearing) {
      next.delete(name)
    }
  }
  return next
}

/** The query string without any change parameters (back to the booking). */
export function withoutChange(params: URLSearchParams): URLSearchParams {
  return applyChange(params, { change: null })
}

/** What the widget's Back button undoes in each view. */
export const backChange: Record<ManageView, ChangeChanges | null> = {
  overview: null,
  pickTime: { change: null },
  confirmChange: { time: null },
}

/**
 * 409s that mean "the booking is no longer what you see": the text to show after reloading it, or null
 * for other errors. Shared by cancel and reschedule.
 */
export function staleBookingMessage(error: Error): TextKey | null {
  if (!(error instanceof ApiError) || error.status !== 409) return null
  switch (error.code) {
    case 'booking.cancel_too_late':
    case 'booking.change_too_late':
      return 'error.tooLateNow'
    case 'booking.not_active':
    case 'booking.changed_concurrently':
      return 'error.changedConcurrently'
    default:
      return null
  }
}
