import { queryOptions } from '@tanstack/react-query'
import type { ApiClient } from '../api/client'
import { getShop, getSlots, type SlotsRequest } from '../api/publicApi'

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
