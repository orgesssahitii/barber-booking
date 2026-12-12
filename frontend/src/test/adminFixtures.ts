import type { ServiceCatalog, SettingsStaff, ShopProfile, ShopSettings, ImagePurpose, UploadedImage, GalleryItem } from '../api/settingsTypes'
import type { CalendarSetup, CalendarStaff, StaffAppointment, StaffMe, StaffRole } from '../api/staffTypes'
import type { DayOfWeekName } from '../api/types'

// Test data for the staff dashboard, shaped like the staff API's answers (the placeholder seed, trimmed).
// The day the tests look at is Monday 7 June 2027 (summer time, +02:00), the same "today" as the booking tests.

export const STAFF_API = 'http://localhost/api/staff'
export const DAY = '2027-06-07'

export const ARBEN = 1 // Owner + barber (Men), split shift
export const DRITON = 2 // Staff (Men)
export const ELIRA = 3 // Staff (Women)

const workDays: DayOfWeekName[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

const shifts = (ranges: [string, string][]) =>
  workDays.flatMap((dayOfWeek) => ranges.map(([startTime, endTime]) => ({ dayOfWeek, startTime, endTime })))

const staff: CalendarStaff[] = [
  {
    id: ARBEN, displayName: 'Arben', role: 'Owner', color: '#2563EB', departmentIds: [1], serviceIds: [1, 2],
    workingHours: shifts([['09:00:00', '13:00:00'], ['14:00:00', '18:00:00']]),
  },
  {
    id: DRITON, displayName: 'Driton', role: 'Staff', color: '#16A34A', departmentIds: [1], serviceIds: [1, 2],
    workingHours: shifts([['12:00:00', '20:00:00']]),
  },
  {
    id: ELIRA, displayName: 'Elira', role: 'Staff', color: '#DB2777', departmentIds: [2], serviceIds: [6],
    workingHours: shifts([['09:00:00', '17:00:00']]),
  },
]

export const setup: CalendarSetup = {
  shop: { id: 1, name: 'Olluri Hair', slug: 'olluri-hair', timeZone: 'Europe/Belgrade', slotIntervalMinutes: 15, phone: '+38344123456' },
  openingHours: workDays.map((dayOfWeek) => ({
    dayOfWeek, openTime: '09:00:00', closeTime: dayOfWeek === 'Saturday' ? '18:00:00' : '20:00:00',
  })),
  departments: [
    { id: 1, name: 'Meshkuj', nameEn: 'Men', sortOrder: 1 },
    { id: 2, name: 'Femra', nameEn: 'Women', sortOrder: 2 },
  ],
  services: [
    { id: 1, departmentId: 1, name: 'Qethje', nameEn: 'Haircut', durationMinutes: 30, bufferAfterMinutes: 0, price: 8 },
    { id: 2, departmentId: 1, name: 'Rregullim mjekre', nameEn: null, durationMinutes: 20, bufferAfterMinutes: 5, price: 5 },
    { id: 6, departmentId: 2, name: 'Ngjyrosje', nameEn: 'Colouring', durationMinutes: 90, bufferAfterMinutes: 10, price: 35 },
  ],
  staff,
}

/** Who is logged in: the owner by default; `role` picks one of the seed people with that role. */
export function me(role: StaffRole = 'Owner'): StaffMe {
  const person = role === 'Owner' ? staff[0] : staff[1]
  return {
    userId: role === 'Owner' ? 10 : 11,
    email: role === 'Owner' ? 'arben@example.test' : 'driton@example.test',
    displayName: person?.displayName ?? '?',
    role,
    shopId: 1,
    staffId: person?.id ?? 0,
    language: 'sq',
  }
}

/** Besnik's haircut with Arben, Monday 10:00–10:30. */
export function appointment(overrides: Partial<StaffAppointment> = {}): StaffAppointment {
  return {
    id: 41,
    staffId: ARBEN,
    staffName: 'Arben',
    serviceId: 1,
    serviceName: 'Qethje',
    serviceNameEn: 'Haircut',
    departmentId: 1,
    customerId: 5,
    customerName: 'Besnik Krasniqi',
    customerPhone: '+38344111222',
    customerNoShowCount: 0,
    startLocal: `${DAY}T10:00:00+02:00`,
    endLocal: `${DAY}T10:30:00+02:00`,
    status: 'Booked',
    source: 'Phone',
    price: 8,
    notes: null,
    rowVersion: 'AAAAAAAAB9E=',
    canEdit: true,
    ...overrides,
  }
}

/** Settings/Profile: the seed's contact details and pin. */
export const shopProfile: ShopProfile = {
  name: 'Olluri Hair',
  phone: '+383 48 100 040',
  email: null,
  address: 'Rr. Fadil Vata 57, Prishtinë',
  descriptionSq: 'Sallon flokësh për meshkuj dhe femra në Prishtinë.',
  descriptionEn: 'Hair salon for men and women in Prishtina.',
  instagramUrl: 'https://www.instagram.com/ollurihair/',
  facebookUrl: 'https://www.facebook.com/ollurihair/',
  tikTokUrl: null,
  latitude: 42.6629,
  longitude: 21.1655,
}

/** A processed upload as the server describes it (folder = a fixed fake id). */
export function uploadedImage(id: number, purpose: ImagePurpose = 'Logo'): UploadedImage {
  const folder = `/media/shops/1/images/${String(id).padStart(32, '0')}`
  return {
    id, purpose, width: 600, height: 150, hasTransparency: true,
    url: `${folder}/480.webp`, srcset: `${folder}/480.webp 480w`,
    variants: [{ url: `${folder}/480.webp`, width: 480 }],
    fallbackUrl: `${folder}/fallback.png`, createdUtc: '2027-06-07T06:00:00Z',
  }
}

/** A gallery photo; position = sortOrder. */
export function galleryItem(id: number, caption: string | null, overrides: Partial<GalleryItem> = {}): GalleryItem {
  const folder = `/media/shops/1/images/${String(id).padStart(32, 'a')}`
  return {
    id, url: `${folder}/960.webp`, srcset: `${folder}/480.webp 480w, ${folder}/960.webp 960w`, width: 960, height: 1200,
    caption, captionEn: null, departmentId: null, isPublished: true, sortOrder: id, createdUtc: '2027-06-01T09:00:00Z',
    uploadedBy: 'Arben', peoplePermissionConfirmedUtc: '2027-06-01T09:00:00Z', ...overrides,
  }
}

export const shopSettings: ShopSettings = {
  id: 1,
  name: 'Olluri Hair',
  slug: 'olluri-hair',
  timeZone: 'Europe/Belgrade',
  slotIntervalMinutes: 15,
  cancellationCutoffHours: 2,
  reminderHours: 24,
  notifyMeOfOnlineBookings: false,
  phone: '+38344123456',
  email: null,
  address: null,
  openingHours: setup.openingHours,
}

export const serviceCatalog: ServiceCatalog = {
  departments: [
    { id: 1, name: 'Meshkuj', nameEn: 'Men', sortOrder: 1, isActive: true },
    { id: 2, name: 'Femra', nameEn: 'Women', sortOrder: 2, isActive: true },
  ],
  services: setup.services.map((s) => ({
    ...s,
    description: null,
    descriptionEn: null,
    showOnWebsite: true,
    isActive: true,
    staffIds: staff.filter((p) => p.serviceIds.includes(s.id)).map((p) => p.id),
    hasAppointments: s.id === 1,
  })),
}

export const settingsStaff: SettingsStaff[] = staff.map((p) => ({
  id: p.id,
  displayName: p.displayName,
  role: p.role,
  color: p.color,
  isActive: true,
  departmentIds: p.departmentIds,
  serviceIds: p.serviceIds,
  workingHours: p.workingHours,
  login: p.id === ARBEN
    ? { status: 'Active', email: 'arben@example.test', invitationExpiresUtc: null }
    : { status: 'None', email: null, invitationExpiresUtc: null },
  isCurrentUser: p.id === ARBEN,
}))
