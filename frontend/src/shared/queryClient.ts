import { QueryClient } from '@tanstack/react-query'

/** The cache shared by every query of one island. Tests create their own with retries off. */
export function createQueryClient(options: { retry?: number } = {}): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000, // reuse fetched data for 30 s before refetching in the background
        retry: options.retry ?? 1,
        refetchOnWindowFocus: false, // a booking form should not jump around when you switch tabs
      },
    },
  })
}
