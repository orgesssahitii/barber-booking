// TypeScript mirrors of the staff API's DTOs (Web/Api/StaffApiRequests.cs and Application/Calendar/...).
// Dates are the shop's calendar dates ("yyyy-MM-dd"); times with an offset ("2027-06-08T10:00:00+02:00")
// are the shop's wall clock, as the server wrote them.

import type { AppointmentStatus, DayOfWeekName, SlotsResult } from './types'

export type { AppointmentStatus }

export type StaffRole = 'Staff' | 'Reception' | 'Owner'
export type BookingSource = 'Online' | 'Phone' | 'Instagram' | 'WalkIn'
/** The sources staff can choose when adding a booking (online bookings come only from the website). */
export type StaffBookingSource = Exclude<BookingSource, 'Online'>

/** StaffMeDto */
export interface StaffMe {
  userId: number
  email: string | null
  displayName: string
  role: StaffRole
  shopId: number
  staffId: number
  language: string | null
}

/** Calendar/GetCalendarSetup/CalendarSetupDto */
export interface CalendarSetup {
  shop: { id: number; name: string; slug: string; timeZone: string; slotIntervalMinutes: number; phone: string | null }
  openingHours: { dayOfWeek: DayOfWeekName; openTime: string; closeTime: string }[]
  departments: { id: number; name: string; nameEn: string | null; sortOrder: number }[]
  services: CalendarService[]
  staff: CalendarStaff[]
}

export interface CalendarService {
  id: number
  departmentId: number
  name: string
  nameEn: string | null
  durationMinutes: number
  bufferAfterMinutes: number
  price: number
}

export interface CalendarStaff {
  id: number
  displayName: string
  role: StaffRole
  color: string
  departmentIds: number[]
  serviceIds: number[]
  workingHours: { dayOfWeek: DayOfWeekName; startTime: string; endTime: string }[]
}

/** Calendar/Common/StaffAppointmentDto */
export interface StaffAppointment {
  id: number
  staffId: number
  staffName: string
  serviceId: number
  serviceName: string
  serviceNameEn: string | null
  departmentId: number
  customerId: number
  customerName: string
  /** null: a walk-in added without a phone number. */
  customerPhone: string | null
  customerNoShowCount: number
  startLocal: string
  endLocal: string
  status: AppointmentStatus
  source: BookingSource
  price: number
  notes: string | null
  /** Base64 of the SQL Server rowversion: send it back with a change (optimistic concurrency). */
  rowVersion: string
  canEdit: boolean
}

export interface QuickAddBody {
  /** null only for a walk-in without a phone (then customerName is required). */
  customerPhone: string | null
  customerName: string | null
  serviceId: number
  staffId: number
  /** Shop local time without offset: "2027-06-08T10:00". */
  startLocal: string
  source: StaffBookingSource
  notes: string | null
  overrideWarnings: boolean
}

/** Either a status change or a move (time and/or staff), never both. */
export type UpdateAppointmentBody =
  | { rowVersion: string; status: AppointmentStatus }
  | { rowVersion: string; staffId: number; startLocal: string; overrideWarnings: boolean }

/** Customers/SearchCustomers/CustomerSearchResultDto */
export interface CustomerMatch {
  id: number
  name: string
  phone: string
  noShowCount: number
  lastVisitLocal: string | null
  notes: string | null
}

/** Calendar/TimeOff/TimeOffDto */
export interface TimeOff {
  id: number
  staffId: number
  startLocal: string
  endLocal: string
  reason: string | null
  canEdit: boolean
}

/** The live event from /hubs/calendar (Web/Realtime/CalendarChangedEvent). No personal data. */
export interface CalendarChangedEvent {
  kind: 'appointment.created' | 'appointment.updated' | 'timeoff.changed' | 'setup.changed'
  staffIds: number[]
  dates: string[]
  appointmentId: number | null
  source: BookingSource | null
}

/** Placement codes in 409 answers (Calendar/Common/StaffBookingRules). */
export type PlacementWarning = 'lead_time' | 'outside_hours' | 'buffer' | 'not_offered'
export type PlacementConflict = 'overlaps_appointment' | 'time_off'

export type { SlotsResult }
