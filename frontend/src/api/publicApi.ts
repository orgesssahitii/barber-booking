import type { ApiClient } from './client'
import type { PublicShop, SlotsResult } from './types'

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
