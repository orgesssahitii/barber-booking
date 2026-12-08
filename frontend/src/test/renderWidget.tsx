import { render } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { vi } from 'vitest'
import { createApiClient } from '../api/client'
import { BookingWidget } from '../booking/BookingWidget'
import type { Language, MountConfig } from '../shared/mountConfig'
import { createQueryClient } from '../shared/queryClient'
import { API_BASE, NOW, SLUG, TOKEN } from './fixtures'

interface Options {
  language?: Language
  mode?: 'book' | 'manage'
  /** The page's path + query string, e.g. "/sq/rezervo?department=1". */
  url?: string
}

/**
 * Renders the booking island the way the MVC page mounts it: same providers, same config shape.
 * Only the clock is fixed (Monday 7 June 2027, 08:00 in Prishtina), so "today" and the 14-day date
 * strip are the same on every run.
 */
export function renderWidget({ language = 'sq', mode = 'book', url }: Options = {}) {
  // Only Date is faked: timers stay real, so TanStack Query, MSW and user-event work as usual.
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(NOW)

  const page = language === 'sq' ? '/sq/rezervo' : '/en/book'
  const managePage = language === 'sq' ? `/sq/rezervimi/${TOKEN}` : `/en/booking/${TOKEN}`
  window.history.replaceState(null, '', url ?? (mode === 'manage' ? managePage : page))

  const config: MountConfig = {
    shopSlug: SLUG,
    language,
    apiBase: API_BASE,
    mode,
    manageToken: mode === 'manage' ? TOKEN : null,
    manageUrlTemplate: language === 'sq' ? '/sq/rezervimi/{token}' : '/en/booking/{token}',
    bookingUrl: page,
  }

  // A fresh cache per test (no data leaks between tests) and no retries (errors show at once).
  const queryClient = createQueryClient({ retry: 0 })
  const user = userEvent.setup()
  const view = render(
    <BookingWidget services={{ config, api: createApiClient(API_BASE) }} queryClient={queryClient} />,
  )
  return { user, queryClient, ...view }
}
