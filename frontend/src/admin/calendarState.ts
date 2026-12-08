import { useCallback, useEffect, useMemo, useState } from 'react'
import { matchPath, useLocation, useNavigate, useSearchParams } from 'react-router'
import type { CalendarStaff, StaffAppointment } from '../api/staffTypes'
import { addDays, isIsoDate, nowInTimeZone, type IsoDate } from '../shared/dates'
import { useAdmin } from './adminContext'

// Where the dashboard keeps its state: in the URL, like the booking widget.
//   path:   /admin/day/2027-06-08 or /admin/week/2027-06-08   (React Router, basename /admin)
//   query:  department=1        department filter
//           staff=all | 3       whose calendar (no value = the default: Staff see their own column)
//           appointment=42      the details panel
//           new=1&for=3&at=2027-06-08T10:00   the quick add drawer, pre-filled
// A refresh, a bookmark or Back/Forward all keep the place; filters are replaced, not pushed, so Back
// does not step through every filter click.

export type CalendarView = 'day' | 'week'

export function useCalendarRoute(): { view: CalendarView; date: IsoDate | null } {
  const { pathname } = useLocation()
  const match = matchPath('/:view/:date', pathname)
  const view: CalendarView = match?.params.view === 'week' ? 'week' : 'day'
  const date = match?.params.date
  return { view, date: isIsoDate(date) ? date : null }
}

/** The shop's "now", refreshed every 30 s (for the now line and "has it started?"). */
export function useShopNow(): { date: IsoDate; minutes: number } {
  const { setup, now } = useAdmin()
  const read = useCallback(() => nowInTimeZone(setup.shop.timeZone, now()), [setup.shop.timeZone, now])
  const [value, setValue] = useState(read)
  useEffect(() => {
    const timer = setInterval(() => { setValue(read()) }, 30_000)
    return () => { clearInterval(timer) }
  }, [read])
  return value
}

/** Staff who take bookings (offer at least one service): the calendar's columns. */
export function bookableStaff(staff: CalendarStaff[]): CalendarStaff[] {
  return staff.filter((s) => s.serviceIds.length > 0)
}

export interface CalendarFilters {
  departmentId: number | null
  /** One staff member, or null for everyone. */
  staffId: number | null
  /** What "everyone" defaults to for this user: Staff see their own column first. */
  defaultStaffId: number | null
}

export function useCalendarFilters() {
  const [params, setParams] = useSearchParams()
  const { me, setup } = useAdmin()
  const location = useLocation()
  const navigate = useNavigate()

  const filters = useMemo<CalendarFilters>(() => {
    const department = Number(params.get('department'))
    const departmentId = setup.departments.some((d) => d.id === department) ? department : null
    const bookable = bookableStaff(setup.staff)
    const defaultStaffId = me.role === 'Staff' && bookable.some((s) => s.id === me.staffId) ? me.staffId : null
    const staffParam = params.get('staff')
    const chosen = Number(staffParam)
    const staffId = staffParam === 'all'
      ? null
      : bookable.some((s) => s.id === chosen) ? chosen : defaultStaffId
    return { departmentId, staffId, defaultStaffId }
  }, [params, me, setup])

  const appointmentId = Number(params.get('appointment')) || null
  const newBooking = params.get('new') === '1'
    ? { staffId: Number(params.get('for')) || null, at: params.get('at') }
    : null

  const update = useCallback((change: (next: URLSearchParams) => void, options: { push?: boolean } = {}) => {
    const next = new URLSearchParams(params)
    change(next)
    setParams(next, options.push ? { state: { panel: true } } : { replace: true, state: location.state as unknown })
  }, [params, setParams, location.state])

  return {
    ...filters,
    appointmentId,
    newBooking,
    setDepartment: (id: number | null) => {
      update((next) => { if (id === null) next.delete('department'); else next.set('department', String(id)) })
    },
    setStaff: (id: number | null) => {
      update((next) => {
        if (id === filters.defaultStaffId) next.delete('staff')
        else next.set('staff', id === null ? 'all' : String(id))
      })
    },
    /** Panels are pushed, so the browser's (or the phone's) Back button closes them. */
    openAppointment: (id: number) => {
      update((next) => { clearPanels(next); next.set('appointment', String(id)) }, { push: true })
    },
    openNewBooking: (prefill: { staffId?: number | null; at?: string | null } = {}) => {
      update((next) => {
        clearPanels(next)
        next.set('new', '1')
        if (prefill.staffId) next.set('for', String(prefill.staffId))
        if (prefill.at) next.set('at', prefill.at)
      }, { push: true })
    },
    closePanel: () => {
      if ((location.state as { panel?: boolean } | null)?.panel) void navigate(-1)
      else update(clearPanels)
    },
  }
}

function clearPanels(params: URLSearchParams) {
  for (const key of ['appointment', 'new', 'for', 'at']) params.delete(key)
}

/** The filters' part of the query string, for links to another day or view (panels are left behind). */
export function filterSearch(search: string): string {
  const params = new URLSearchParams(search)
  clearPanels(params)
  const text = params.toString()
  return text ? `?${text}` : ''
}

export function useCalendarLinks() {
  const { search } = useLocation()
  const kept = filterSearch(search)
  return {
    day: (date: IsoDate) => `/day/${date}${kept}`,
    week: (date: IsoDate) => `/week/${date}${kept}`,
  }
}

export function stepDate(view: CalendarView, date: IsoDate, direction: 1 | -1): IsoDate {
  return addDays(date, direction * (view === 'week' ? 7 : 1))
}

/** Appointments the filters let through (cancelled ones never come from the API by default). */
export function visibleAppointments(appointments: StaffAppointment[], filters: CalendarFilters): StaffAppointment[] {
  return appointments.filter((a) =>
    (filters.departmentId === null || a.departmentId === filters.departmentId)
    && (filters.staffId === null || a.staffId === filters.staffId))
}

/**
 * The staff to show: bookable staff in the department (or the one chosen), plus anyone who has a visible
 * appointment (e.g. a stylist who no longer offers the service but still has a booking).
 */
export function visibleStaff(setup: { staff: CalendarStaff[] }, filters: CalendarFilters, appointments: StaffAppointment[]): CalendarStaff[] {
  const withAppointments = new Set(appointments.map((a) => a.staffId))
  return setup.staff.filter((s) =>
    (filters.staffId === null || s.id === filters.staffId)
    && ((s.serviceIds.length > 0 && (filters.departmentId === null || s.departmentIds.includes(filters.departmentId)))
      || withAppointments.has(s.id)))
}
