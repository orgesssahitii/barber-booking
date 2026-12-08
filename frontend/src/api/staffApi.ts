import { ApiError, type ApiClient } from './client'
import type {
  CalendarSetup,
  CustomerMatch,
  QuickAddBody,
  StaffAppointment,
  StaffMe,
  TimeOff,
  UpdateAppointmentBody,
} from './staffTypes'

// The staff dashboard's API (/api/staff). Two security details live here so screens never think about them:
//
// 1. Antiforgery. The login is a cookie, and browsers send cookies with requests that other sites start
//    too (cross-site request forgery). So every change (POST/PUT/PATCH/DELETE) must also carry a token in
//    the X-XSRF-TOKEN header. Another site cannot read that token (same-origin policy), so it cannot send it.
//    We fetch it once from GET /antiforgery; if the server says it is no longer valid (e.g. after the login
//    was renewed), we fetch a fresh one and try once more.
// 2. Expired login. A 401 means the cookie is gone or expired: we send the user to the login page, with
//    a return address so they land on the same calendar view afterwards.

export interface StaffApi {
  me(): Promise<StaffMe>
  setup(): Promise<CalendarSetup>
  setLanguage(language: 'sq' | 'en'): Promise<void>
  appointments(from: string, to: string, signal?: AbortSignal): Promise<StaffAppointment[]>
  appointment(id: number, signal?: AbortSignal): Promise<StaffAppointment>
  quickAdd(body: QuickAddBody): Promise<StaffAppointment>
  updateAppointment(id: number, body: UpdateAppointmentBody): Promise<StaffAppointment>
  searchCustomers(search: string, signal?: AbortSignal): Promise<CustomerMatch[]>
  timeOff(from: string, to: string, signal?: AbortSignal): Promise<TimeOff[]>
  /** A token for a plain HTML form post (logout), same antiforgery system as the header. */
  antiforgeryToken(): Promise<string>
}

export function createStaffApi(client: ApiClient, onUnauthorized: () => void): StaffApi {
  let token: Promise<string> | null = null

  function fetchToken(): Promise<string> {
    token = client.get<{ token: string }>('/antiforgery').then((r) => r.token)
    // A failed fetch must not be cached: the next change asks again.
    token.catch(() => { token = null })
    return token
  }

  async function guard<T>(call: () => Promise<T>): Promise<T> {
    try {
      return await call()
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) onUnauthorized()
      throw error
    }
  }

  async function write<T>(method: string, path: string, body?: unknown): Promise<T> {
    const attempt = async (fresh: boolean) => {
      const value = fresh ? await fetchToken() : await (token ?? fetchToken())
      return client.send<T>(method, path, { body, headers: { 'X-XSRF-TOKEN': value } })
    }
    return guard(async () => {
      try {
        return await attempt(false)
      } catch (error) {
        if (error instanceof ApiError && error.code === 'antiforgery.invalid') return attempt(true)
        throw error
      }
    })
  }

  const get = <T>(path: string, params?: Record<string, string | number>, signal?: AbortSignal) =>
    guard(() => client.get<T>(path, params, signal))

  return {
    me: () => get('/me'),
    setup: () => get('/calendar-setup'),
    setLanguage: (language) => write('PUT', '/me/language', { language }),
    appointments: (from, to, signal) => get('/appointments', { from, to }, signal),
    appointment: (id, signal) => get(`/appointments/${id}`, undefined, signal),
    quickAdd: (body) => write('POST', '/appointments', body),
    updateAppointment: (id, body) => write('PATCH', `/appointments/${id}`, body),
    searchCustomers: (search, signal) => get('/customers', { search }, signal),
    timeOff: (from, to, signal) => get('/time-off', { from, to }, signal),
    antiforgeryToken: () => fetchToken(),
  }
}
