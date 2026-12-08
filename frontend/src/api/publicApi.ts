import type { ApiClient } from './client'
import type { AppointmentConfirmation, CreateAppointmentRequest, PublicShop, SlotsResult } from './types'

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
}

export function getSlots(api: ApiClient, slug: string, request: SlotsRequest, signal?: AbortSignal): Promise<SlotsResult> {
  return api.get<SlotsResult>(
    `/${encodeURIComponent(slug)}/slots`,
    { serviceId: request.serviceId, staffId: request.staffId, date: request.date },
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
