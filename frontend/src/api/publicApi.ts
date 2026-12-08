import type { ApiClient } from './client'
import type { PublicShop } from './types'

// One function per backend endpoint (Web/Api/PublicApi.cs). Screens call these through TanStack Query.

export function getShop(api: ApiClient, slug: string, signal?: AbortSignal): Promise<PublicShop> {
  return api.get<PublicShop>(`/${encodeURIComponent(slug)}`, undefined, signal)
}
