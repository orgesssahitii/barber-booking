import { queryOptions } from '@tanstack/react-query'
import { ApiError, type ApiClient } from '../api/client'
import { getAppointment, getShop, getSlots, type SlotsRequest } from '../api/publicApi'

// Query definitions in one place. queryOptions() bundles the cache key with the function that loads it,
// so useQuery, prefetchQuery and fetchQuery all use the same key for the same data.
// Rule of thumb for keys: everything the request depends on goes in the key, so a different service,
// staff member or date is a different cache entry.

export function shopQuery(api: ApiClient, slug: string) {
  return queryOptions({
    queryKey: ['shop', slug],
    queryFn: ({ signal }) => getShop(api, slug, signal),
    staleTime: 5 * 60_000, // services and prices rarely change while someone is booking
  })
}

export function slotsQuery(api: ApiClient, slug: string, request: SlotsRequest) {
  return queryOptions({
    queryKey: ['slots', slug, request.serviceId, request.staffId ?? 'any', request.date],
    queryFn: ({ signal }) => getSlots(api, slug, request, signal),
    staleTime: 30_000, // free times change when others book: refresh after 30 s
  })
}

/** The booking behind a manage link. Always fresh: the shop may have changed it in the meantime. */
export function appointmentQuery(api: ApiClient, token: string) {
  return queryOptions({
    queryKey: ['appointment', token],
    queryFn: ({ signal }) => getAppointment(api, token, signal),
    staleTime: 0,
    // An unknown token stays unknown: retrying a 404 only delays the "not found" message.
    retry: (failureCount, error) => !(error instanceof ApiError && error.status === 404) && failureCount < 1,
  })
}