import type { ApiClient } from './client'
import type {
  AppointmentConfirmation,
  AppointmentDetails,
  CreateAppointmentRequest,
  PublicShop,
  RescheduleRequest,
  SlotsResult,
} from './types'

// One function per backend endpoint (Web/Api/PublicApi.cs). Screens call these through TanStack Query.

export function getShop(api: ApiClient, slug: string, signal?: AbortSignal): Promise<PublicShop> {
  return api.get<PublicShop>(`/${encodeURIComponent(slug)}`, undefined, signal)
}

export interface SlotsRequest {
  serviceId: number
  /** null = anyone available */
  staffId: number | null
  /** "yyyy-MM-dd", shop local date */
  date: string
  /** Moving a booking: its manage token, so the booking's own time counts as free. */
  manageToken?: string | null
}

export function getSlots(api: ApiClient, slug: string, request: SlotsRequest, signal?: AbortSignal): Promise<SlotsResult> {
  return api.get<SlotsResult>(
    `/${encodeURIComponent(slug)}/slots`,
    { serviceId: request.serviceId, staffId: request.staffId, date: request.date, token: request.manageToken ?? null },
    signal,
  )
}

/**
 * Books an appointment. 201 -> the confirmation. Errors arrive as ApiError: 400 (field errors),
 * 409 code "booking.slot_taken" with problem.availableSlots, 429 (too many attempts).
 * A filled honeypot gets 202 with no body: then the result is null.
 */
export function createAppointment(
  api: ApiClient,
  slug: string,
  request: CreateAppointmentRequest,
): Promise<AppointmentConfirmation | null> {
  return api.post<AppointmentConfirmation | null>(`/${encodeURIComponent(slug)}/appointments`, request)
}

// The customer's manage link: the token is the key (no shop slug in these URLs).
const appointmentPath = (token: string) => `/appointments/${encodeURIComponent(token)}`

/** 404 code "booking.not_found" for an unknown token. */
export function getAppointment(api: ApiClient, token: string, signal?: AbortSignal): Promise<AppointmentDetails> {
  return api.get<AppointmentDetails>(appointmentPath(token), undefined, signal)
}

/** Idempotent. 409: "booking.cancel_too_late" (problem.deadlineLocal), "booking.not_active", "booking.changed_concurrently". */
export async function cancelAppointment(api: ApiClient, token: string): Promise<AppointmentDetails> {
  return required(await api.post<AppointmentDetails | null>(`${appointmentPath(token)}/cancel`, {}))
}

/** 409: "booking.slot_taken" (problem.availableSlots), "booking.change_too_late", "booking.not_active" ... */
export async function rescheduleAppointment(
  api: ApiClient,
  token: string,
  request: RescheduleRequest,
): Promise<AppointmentDetails> {
  return required(await api.post<AppointmentDetails | null>(`${appointmentPath(token)}/reschedule`, request))
}

function required<T>(value: T | null): T {
  if (value === null) throw new Error('The server sent no data.')
  return value
}
