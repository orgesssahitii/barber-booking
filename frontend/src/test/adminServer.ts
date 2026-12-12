import { http, HttpResponse } from 'msw'
import type { SaveServiceBody, SaveStaffBody } from '../api/settingsTypes'
import type { QuickAddBody, StaffAppointment, UpdateAppointmentBody } from '../api/staffTypes'
import type { SlotsResult } from '../api/types'
import {
  appointment, DAY, me, serviceCatalog, settingsStaff, setup, shopProfile, shopSettings, STAFF_API,
} from './adminFixtures'

// The staff API's default answers for the dashboard tests (added to the shared MSW server in server.ts).
// A test swaps one with server.use(...), e.g. to answer 409 to the first try.

/** What a quick add would save: the body echoed back as an appointment. */
export function savedFrom(body: QuickAddBody): StaffAppointment {
  const service = setup.services.find((s) => s.id === body.serviceId)
  const person = setup.staff.find((s) => s.id === body.staffId)
  return appointment({
    id: 77,
    staffId: body.staffId,
    staffName: person?.displayName ?? '?',
    serviceId: body.serviceId,
    serviceName: service?.name ?? '?',
    customerName: body.customerName ?? 'Besnik Krasniqi',
    customerPhone: body.customerPhone,
    startLocal: `${body.startLocal}:00+02:00`,
    endLocal: `${body.startLocal}:00+02:00`,
    source: body.source,
    notes: body.notes,
  })
}

/** A 409 the way the server sends it (ProblemDetails with a code and extensions). */
export function conflict(code: string, extensions: Record<string, unknown> = {}) {
  return HttpResponse.json({ status: 409, title: 'Conflict', code, ...extensions }, { status: 409 })
}

/** The day's free times as the server lists them in a slot_taken answer. */
export function freeTimes(staffId: number, times: string[]): SlotsResult {
  const slots = times.map((time) => ({ startUtc: `${DAY}T00:00:00Z`, startLocal: `${DAY}T${time}:00+02:00` }))
  return {
    shopSlug: setup.shop.slug,
    serviceId: 1,
    localDate: DAY,
    timeZone: setup.shop.timeZone,
    staff: [{ staffId, displayName: '?', color: '#888888', slots }],
    slots: slots.map((s) => ({ ...s, staffIds: [staffId] })),
  }
}

export const staffHandlers = [
  http.get(`${STAFF_API}/antiforgery`, () => HttpResponse.json({ token: 'test-token' })),
  http.get(`${STAFF_API}/me`, () => HttpResponse.json(me())),
  http.get(`${STAFF_API}/calendar-setup`, () => HttpResponse.json(setup)),
  http.get(`${STAFF_API}/appointments`, () => HttpResponse.json([appointment()])),
  http.get(`${STAFF_API}/appointments/:id`, ({ params }) =>
    params['id'] === '41'
      ? HttpResponse.json(appointment())
      : HttpResponse.json({ status: 404, title: 'Not found', code: 'appointment.not_found' }, { status: 404 })),
  http.get(`${STAFF_API}/time-off`, () => HttpResponse.json([])),
  http.get(`${STAFF_API}/customers`, () => HttpResponse.json([])),
  http.post(`${STAFF_API}/appointments`, async ({ request }) =>
    HttpResponse.json(savedFrom((await request.json()) as QuickAddBody), { status: 201 })),
  http.patch(`${STAFF_API}/appointments/:id`, async ({ request }) => {
    const body = (await request.json()) as UpdateAppointmentBody
    if ('status' in body) return HttpResponse.json(appointment({ status: body.status, rowVersion: 'AAAAAAAAB9I=' }))
    const person = setup.staff.find((s) => s.id === body.staffId)
    return HttpResponse.json(appointment({
      staffId: body.staffId,
      staffName: person?.displayName ?? '?',
      startLocal: `${body.startLocal}:00+02:00`,
      rowVersion: 'AAAAAAAAB9I=',
    }))
  }),

  http.get(`${STAFF_API}/settings`, () => HttpResponse.json(shopSettings)),
  http.put(`${STAFF_API}/settings`, () => HttpResponse.json(shopSettings)),
  http.get(`${STAFF_API}/settings/profile`, () => HttpResponse.json(shopProfile)),
  http.put(`${STAFF_API}/settings/profile`, () => HttpResponse.json(shopProfile)),
  http.get(`${STAFF_API}/settings/profile/images`, () => HttpResponse.json({ logo: null, logoMark: null, hero: null })),
  http.get(`${STAFF_API}/settings/gallery`, () => HttpResponse.json([])),
  http.get(`${STAFF_API}/settings/services`, () => HttpResponse.json(serviceCatalog)),
  http.put(`${STAFF_API}/settings/services/:id`, async ({ params, request }) => {
    const body = (await request.json()) as SaveServiceBody
    return HttpResponse.json({ ...body, id: Number(params['id']), hasAppointments: false })
  }),
  http.get(`${STAFF_API}/settings/staff`, () => HttpResponse.json(settingsStaff)),
  http.post(`${STAFF_API}/settings/staff`, async ({ request }) => {
    const body = (await request.json()) as SaveStaffBody
    return HttpResponse.json({
      ...body, id: 9, login: { status: 'None', email: null, invitationExpiresUtc: null }, isCurrentUser: false,
    }, { status: 201 })
  }),
]
