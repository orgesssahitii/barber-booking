import { render } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { vi } from 'vitest'
import { createApiClient } from '../api/client'
import { createStaffApi } from '../api/staffApi'
import type { CalendarChangedEvent, StaffRole } from '../api/staffTypes'
import { AdminApp } from '../admin/AdminApp'
import type { AdminServices } from '../admin/adminContext'
import type { HubConnectionLike } from '../admin/liveUpdates'
import type { Language } from '../shared/mountConfig'
import { createQueryClient } from '../shared/queryClient'
import { DAY, me, STAFF_API } from './adminFixtures'
import { server } from './server'

interface Options {
  /** Who is logged in (default the owner, Arben). */
  role?: StaffRole
  language?: Language
  /** The path inside /admin, e.g. "/day/2027-06-07?appointment=41". */
  path?: string
  /** Shop wall-clock time on Monday 7 June 2027, "HH:mm" (default 08:00, before the shop opens). */
  time?: string
}

/** Stands in for the SignalR connection: always "live"; `emit` plays an event from the server. */
function fakeHub() {
  let handler: ((event: CalendarChangedEvent) => void) | undefined
  const connection: HubConnectionLike = {
    on: (_method, h) => { handler = h },
    onreconnecting: () => undefined,
    onreconnected: () => undefined,
    onclose: () => undefined,
    start: () => Promise.resolve(),
    stop: () => Promise.resolve(),
  }
  return { factory: () => connection, emit: (event: CalendarChangedEvent) => { handler?.(event) } }
}

/**
 * Renders the staff dashboard the way the /admin page mounts it, with the real API client against the
 * MSW handlers in adminServer.ts, an in-memory router and a fake live connection. Only Date is faked.
 */
export function renderAdmin({ role = 'Owner', language = 'sq', path = `/day/${DAY}`, time = '08:00' }: Options = {}) {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(`${DAY}T${time}:00+02:00`))

  server.use(http.get(`${STAFF_API}/me`, () => HttpResponse.json({ ...me(role), language })))

  const onUnauthorized = vi.fn()
  const hub = fakeHub()
  const services: AdminServices = {
    config: {
      language,
      basePath: '/admin',
      apiBase: STAFF_API,
      hubUrl: '/hubs/calendar',
      loginUrl: '/sq/hyrje',
      logoutUrls: { sq: '/sq/dalje', en: '/en/logout' },
      siteUrls: { sq: '/sq', en: '/en' },
      logo: { url: '/images/brand/logo-wordmark.png', width: 507, height: 114 },
      logoMark: { url: '/images/brand/logo-mark.png', width: 290, height: 322 },
      defaultLogo: { url: '/images/brand/logo-wordmark.png', width: 507, height: 114 },
      defaultLogoMark: { url: '/images/brand/logo-mark.png', width: 290, height: 322 },
    },
    api: createStaffApi(createApiClient(STAFF_API), onUnauthorized),
    connectHub: hub.factory,
    now: () => new Date(),
  }

  const queryClient = createQueryClient({ retry: 0 })
  const user = userEvent.setup()
  const view = render(<AdminApp services={services} queryClient={queryClient} initialPath={path} />)
  return { user, queryClient, hub, onUnauthorized, ...view }
}
