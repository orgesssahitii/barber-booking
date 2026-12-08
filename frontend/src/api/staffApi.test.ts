import { describe, expect, it, vi } from 'vitest'
import { createApiClient } from './client'
import { createStaffApi } from './staffApi'

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

/** Our client always calls fetch with a string URL. */
const urlOf = (input: RequestInfo | URL) => (typeof input === 'string' ? input : input instanceof URL ? input.href : input.url)
const header = (init: RequestInit | undefined) => (init?.headers as Record<string, string> | undefined)?.['X-XSRF-TOKEN']

describe('staff api', () => {
  it('sends the antiforgery token on changes only, fetching it once', async () => {
    const fetchMock = vi.fn<typeof fetch>((url) => Promise.resolve(
      urlOf(url).endsWith('/antiforgery') ? json(200, { token: 't1' }) : json(200, { id: 1 })))
    const api = createStaffApi(createApiClient('/api/staff', fetchMock), vi.fn())

    await api.appointments('2027-06-08', '2027-06-08')
    await api.updateAppointment(1, { rowVersion: 'AA==', status: 'Completed' })
    await api.updateAppointment(1, { rowVersion: 'AA==', status: 'Booked' })

    const calls = fetchMock.mock.calls.map(([url, init]) => [urlOf(url), init?.method, header(init)])
    expect(calls).toEqual([
      ['/api/staff/appointments?from=2027-06-08&to=2027-06-08', 'GET', undefined],
      ['/api/staff/antiforgery', 'GET', undefined],
      ['/api/staff/appointments/1', 'PATCH', 't1'],
      ['/api/staff/appointments/1', 'PATCH', 't1'],
    ])
  })

  it('fetches a fresh token once when the server rejects the old one', async () => {
    let tokens = 0
    const fetchMock = vi.fn<typeof fetch>((url, init) => {
      if (urlOf(url).endsWith('/antiforgery')) return Promise.resolve(json(200, { token: `t${++tokens}` }))
      return Promise.resolve(header(init) === 't1'
        ? json(400, { status: 400, code: 'antiforgery.invalid' })
        : json(201, { id: 7 }))
    })
    const api = createStaffApi(createApiClient('/api/staff', fetchMock), vi.fn())

    const saved = await api.quickAdd({
      customerPhone: '044 123 456', customerName: 'A', serviceId: 1, staffId: 1,
      startLocal: '2027-06-08T10:00', source: 'Phone', notes: null, overrideWarnings: false,
    })

    expect(saved).toEqual({ id: 7 })
    expect(tokens).toBe(2)
  })

  it('sends the user to the login page when the session has expired', async () => {
    const onUnauthorized = vi.fn()
    const api = createStaffApi(createApiClient('', vi.fn<typeof fetch>().mockResolvedValue(json(401, { status: 401 }))), onUnauthorized)

    await expect(api.me()).rejects.toMatchObject({ status: 401 })
    expect(onUnauthorized).toHaveBeenCalledOnce()
  })
})
