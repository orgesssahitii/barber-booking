// TypeScript mirrors of the owner's settings DTOs (Web/Api/SettingsApi.cs, Application/Settings/...).
// Times are "HH:mm:ss" (C# TimeOnly), days are C# DayOfWeek names.

import type { DayOfWeekName } from './types'
import type { StaffRole } from './staffTypes'

export interface OpeningHoursRange { dayOfWeek: DayOfWeekName; openTime: string; closeTime: string }

/** GetShopSettings/ShopSettingsDto */
export interface ShopSettings {
  id: number
  name: string
  slug: string
  timeZone: string
  slotIntervalMinutes: number
  cancellationCutoffHours: number
  /** Reminder email this many hours before the appointment; 0 = off. */
  reminderHours: number
  /** The logged-in owner's own choice: an email for every new online booking. */
  notifyMeOfOnlineBookings: boolean
  phone: string | null
  email: string | null
  address: string | null
  openingHours: OpeningHoursRange[]
}

export interface UpdateShopSettingsBody {
  slotIntervalMinutes: number
  cancellationCutoffHours: number
  reminderHours: number
  notifyMeOfOnlineBookings: boolean
  openingHours: OpeningHoursRange[]
}

export interface SettingsDepartment { id: number; name: string; nameEn: string | null; sortOrder: number; isActive: boolean }

export interface SettingsService {
  id: number
  departmentId: number
  name: string
  nameEn: string | null
  description: string | null
  descriptionEn: string | null
  durationMinutes: number
  bufferAfterMinutes: number
  price: number
  showOnWebsite: boolean
  isActive: boolean
  staffIds: number[]
  /** Ever booked: then it can only be hidden, never deleted. */
  hasAppointments: boolean
}

export interface ServiceCatalog { departments: SettingsDepartment[]; services: SettingsService[] }

export type SaveServiceBody = Omit<SettingsService, 'id' | 'hasAppointments'>

export interface Shift { dayOfWeek: DayOfWeekName; startTime: string; endTime: string }

export type LoginStatus = 'None' | 'Invited' | 'Active'

export interface SettingsStaff {
  id: number
  displayName: string
  role: StaffRole
  color: string
  isActive: boolean
  departmentIds: number[]
  serviceIds: number[]
  workingHours: Shift[]
  login: { status: LoginStatus; email: string | null; invitationExpiresUtc: string | null }
  isCurrentUser: boolean
}

export type SaveStaffBody = Pick<SettingsStaff, 'displayName' | 'role' | 'color' | 'isActive' | 'departmentIds' | 'serviceIds' | 'workingHours'>

/** The link holds the secret: shown once, never stored by the server. */
export interface InvitationLink { url: string; expiresUtc: string; staff: SettingsStaff }
