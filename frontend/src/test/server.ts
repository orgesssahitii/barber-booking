import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'
import type { AppointmentConfirmation, AppointmentDetails, CreateAppointmentRequest, RescheduleRequest } from '../api/types'
import { staffHandlers } from './adminServer'
import { API_BASE, appointment, shop, SLUG, slotsResult, TOKEN } from './fixtures'

// MSW ("Mock Service Worker") answers the widget's fetch() calls inside the test process, so the real
// API client, TanStack Query and components run unchanged against a fake backend. Each test can swap
// a handler with server.use(...) (e.g. to answer 409), and resetHandlers() puts the defaults back.

/** Free times per date for the default slots handler; dates not listed have none. */
export const defaultSlots: Record<string, string[]> = {
  '2027-06-07': ['10:00', '10:30', '14:00'],
  '2027-06-08': ['09:00', '10:00', '10:30', '16:00'],
}

export function confirmationFor(body: CreateAppointmentRequest): AppointmentConfirmation {
  const service = shop.departments.flatMap((d) => d.services).find((s) => s.id === body.serviceId)
  const startLocal = `${body.startLocal.slice(0, 16)}:00+02:00`
  return {
    appointmentId: 7,
    serviceId: body.serviceId,
    serviceName: service?.name ?? '?',
    serviceNameEn: service?.nameEn ?? null,
    staffId: body.staffId ?? 1,
    staffName: body.staffId === 2 ? 'Driton' : 'Arben',
    startLocal,
    endLocal: startLocal, // not shown anywhere the tests look
    price: service?.price ?? 0,
    manageToken: 'new-token',
  }
}

export const handlers = [
  http.get(`${API_BASE}/appointments/:token`, ({ params }) =>
    params['token'] === TOKEN
      ? HttpResponse.json<AppointmentDetails>(appointment())
      : HttpResponse.json({ status: 404, title: 'Not found', code: 'booking.not_found' }, { status: 404 }),
  ),
  http.get(`${API_BASE}/${SLUG}`, () => HttpResponse.json(shop)),
  http.get(`${API_BASE}/${SLUG}/slots`, ({ request }) => {
    const url = new URL(request.url)
    const date = url.searchParams.get('date') ?? ''
    return HttpResponse.json(slotsResult(date, defaultSlots[date] ?? [], Number(url.searchParams.get('serviceId'))))
  }),
  http.post(`${API_BASE}/${SLUG}/appointments`, async ({ request }) => {
    const body = (await request.json()) as CreateAppointmentRequest
    return HttpResponse.json(confirmationFor(body), { status: 201 })
  }),
  http.post(`${API_BASE}/appointments/:token/cancel`, () =>
    HttpResponse.json<AppointmentDetails>(appointment({ status: 'Cancelled', canChange: false })),
  ),
  http.post(`${API_BASE}/appointments/:token/reschedule`, async ({ request }) => {
    const body = (await request.json()) as RescheduleRequest
    const start = body.startLocal.slice(0, 16)
    return HttpResponse.json<AppointmentDetails>(appointment({ startLocal: `${start}:00+02:00` }))
  }),
]

export const server = setupServer(...handlers, ...staffHandlers)

/** The bodies of the requests a test sent to one endpoint, in order (for "what did we send?" checks). */
export function recordRequests(method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE', urlPart: string): Request[] {
  const seen: Request[] = []
  server.events.on('request:start', ({ request }) => {
    if (request.method === method && request.url.includes(urlPart)) seen.push(request.clone())
  })
  return seen
}
