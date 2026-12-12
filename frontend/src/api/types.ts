// TypeScript mirrors of the backend DTOs (Application layer records, serialised as camelCase JSON).
// Keep these in step with the C# records named in each comment.

/** Shops/GetPublicShop/PublicShopDto */
export interface PublicShop {
  slug: string
  name: string
  timeZone: string
  phone: string | null
  email: string | null
  address: string | null
  latitude: number | null
  longitude: number | null
  descriptionSq: string | null
  descriptionEn: string | null
  instagramUrl: string | null
  facebookUrl: string | null
  tikTokUrl: string | null
  heroImageUrl: string | null
  openingHours: OpeningHours[]
  departments: Department[]
  /** Uploaded by the owner; null = the default brand files / the placeholder hero. */
  logo: PublicImage | null
  logoMark: PublicImage | null
  hero: PublicImage | null
}

/** Media/PublicImageDto: WebP variants (srcset) + a JPEG/PNG fallback. */
export interface PublicImage {
  url: string
  srcset: string
  width: number
  height: number
  fallbackUrl: string
  variants: { url: string; width: number }[]
}

/** DayOfWeek is serialised as a string ("Monday" ...), TimeOnly as "09:00:00". */
export interface OpeningHours {
  dayOfWeek: DayOfWeekName
  openTime: string
  closeTime: string
}

export type DayOfWeekName = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

export interface Department {
  id: number
  name: string
  nameEn: string | null
  sortOrder: number
  services: Service[]
  staff: StaffMember[]
}

export interface Service {
  id: number
  name: string
  nameEn: string | null
  description: string | null
  descriptionEn: string | null
  durationMinutes: number
  /** EUR. */
  price: number
  /** Active staff members who offer this service. */
  staffIds: number[]
}

export interface StaffMember {
  id: number
  displayName: string
  color: string
}

/** Booking/GetAvailableSlots/GetAvailableSlotsResult */
export interface SlotsResult {
  shopSlug: string
  serviceId: number
  /** "yyyy-MM-dd" */
  localDate: string
  timeZone: string
  staff: StaffAvailability[]
  /** All free start times of the day; staffIds = who is free then. */
  slots: Slot[]
}

export interface StaffAvailability {
  staffId: number
  displayName: string
  color: string
  slots: { startUtc: string; startLocal: string }[]
}

export interface Slot {
  startUtc: string
  /** Shop wall-clock time with offset, e.g. "2027-06-08T10:00:00+02:00". Send it back as is when booking. */
  startLocal: string
  staffIds: number[]
}

/** Body of POST /api/public/{slug}/appointments (Web/Api/CreateAppointmentRequest). */
export interface CreateAppointmentRequest {
  serviceId: number
  /** null = anyone available */
  staffId: number | null
  /** Shop wall-clock time, "2027-06-08T10:00". */
  startLocal: string
  customerName: string
  customerPhone: string
  customerEmail: string | null
  notes: string | null
  /** The page's language: the customer's emails (confirmation, reminder) are written in it. */
  language: 'sq' | 'en'
  /** Honeypot: always empty for people. */
  website: string
}

/** Booking/Common/AppointmentConfirmation */
export interface AppointmentConfirmation {
  appointmentId: number
  serviceId: number
  serviceName: string
  serviceNameEn: string | null
  staffId: number
  staffName: string
  /** "2027-06-08T10:00:00+02:00" */
  startLocal: string
  endLocal: string
  price: number
  manageToken: string
}

/** Domain/Enums/AppointmentStatus, serialised as a string. */
export type AppointmentStatus = 'Booked' | 'Completed' | 'Cancelled' | 'NoShow'

/** Booking/ManageAppointment/AppointmentDetails: the booking behind a manage link. */
export interface AppointmentDetails {
  appointmentId: number
  status: AppointmentStatus
  shopSlug: string
  shopName: string
  serviceId: number
  serviceName: string
  serviceNameEn: string | null
  staffId: number
  staffName: string
  /** "2027-06-08T10:00:00+02:00" */
  startLocal: string
  endLocal: string
  price: number
  notes: string | null
  customerName: string
  /** Cancel and reschedule are still allowed (Booked and before the deadline). */
  canChange: boolean
  /** The last moment for online changes, shop wall-clock time with offset. */
  changeDeadlineLocal: string
}

/** Body of POST /api/public/appointments/{token}/reschedule (Web/Api/RescheduleAppointmentRequest). */
export interface RescheduleRequest {
  /** Shop wall-clock time, "2027-06-08T10:00". */
  startLocal: string
  /** null = anyone available (the current stylist is kept when free). */
  staffId: number | null
}
