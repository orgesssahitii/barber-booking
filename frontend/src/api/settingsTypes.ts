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

/** Settings/Profile/ShopProfileDto: what the website, emails and search engines show. */
export interface ShopProfile {
  name: string
  phone: string | null
  email: string | null
  address: string | null
  descriptionSq: string | null
  descriptionEn: string | null
  instagramUrl: string | null
  facebookUrl: string | null
  tikTokUrl: string | null
  /** Both null = no map pin. */
  latitude: number | null
  longitude: number | null
}

/** The whole profile; empty optional text = cleared. mapLocation: "lat, lng" or a Google Maps link; empty = no map. */
export interface UpdateShopProfileBody {
  name: string
  phone: string
  email: string
  address: string
  descriptionSq: string
  descriptionEn: string
  instagramUrl: string
  facebookUrl: string
  tikTokUrl: string
  mapLocation: string
}

export type ImagePurpose = 'Logo' | 'LogoMark' | 'Hero' | 'Gallery'
/** The three image places of the profile (URL segment). */
export type ShopImageSlot = 'logo' | 'logoMark' | 'hero'

/** Media/UploadedImageDto: a processed upload (WebP widths + JPEG/PNG fallback). */
export interface UploadedImage {
  id: number
  purpose: ImagePurpose
  width: number
  height: number
  hasTransparency: boolean
  /** The largest WebP. */
  url: string
  srcset: string
  variants: { url: string; width: number }[]
  fallbackUrl: string
  createdUtc: string
}

/** Media/ShopBrandingDto: null = not uploaded (the default logo / no icon / the placeholder photo). */
export type ShopImages = Record<ShopImageSlot, UploadedImage | null>

/** Gallery/Manage/GalleryItemDto. srcset is empty for the static sample photos. */
export interface GalleryItem {
  id: number
  url: string
  srcset: string
  width: number | null
  height: number | null
  caption: string | null
  captionEn: string | null
  departmentId: number | null
  isPublished: boolean
  sortOrder: number
  createdUtc: string
  uploadedBy: string | null
  peoplePermissionConfirmedUtc: string | null
}

export interface UpdateGalleryItemBody {
  caption: string
  captionEn: string
  departmentId: number | null
  isPublished: boolean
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
