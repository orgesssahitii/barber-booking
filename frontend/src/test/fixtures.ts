import type { AppointmentDetails, PublicShop, Slot, SlotsResult } from '../api/types'

// Test data shaped like the real API answers (the Olluri Hair placeholder seed, trimmed down).
// "Now" in the component tests is Monday 7 June 2027, 08:00 in Prishtina (06:00 UTC, summer time +02:00).

export const NOW = new Date('2027-06-07T06:00:00Z')
export const TODAY = '2027-06-07'
export const SLUG = 'olluri-hair'
export const API_BASE = 'http://localhost/api/public'
export const TOKEN = 'tok_abc-123'

const weekday = (dayOfWeek: PublicShop['openingHours'][number]['dayOfWeek']) => ({
  dayOfWeek,
  openTime: '09:00:00',
  closeTime: dayOfWeek === 'Saturday' ? '18:00:00' : '20:00:00',
})

export const shop: PublicShop = {
  slug: SLUG,
  name: 'Olluri Hair',
  timeZone: 'Europe/Belgrade',
  phone: '+383 44 123 456',
  email: null,
  address: 'Rruga Agim Ramadani, Prishtinë',
  latitude: null,
  longitude: null,
  descriptionSq: null,
  descriptionEn: null,
  instagramUrl: null,
  facebookUrl: null,
  tikTokUrl: null,
  logo: null,
  logoMark: null,
  hero: null,
  heroImageUrl: null,
  openingHours: (['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'] as const).map(weekday),
  departments: [
    {
      id: 1,
      name: 'Meshkuj',
      nameEn: 'Men',
      sortOrder: 1,
      services: [
        {
          id: 1,
          name: 'Qethje',
          nameEn: 'Haircut',
          description: null,
          descriptionEn: null,
          durationMinutes: 30,
          price: 8,
          staffIds: [1, 2],
        },
        {
          id: 2,
          name: 'Rregullim mjekre',
          // No English name: the English page falls back to the Albanian one.
          nameEn: null,
          description: null,
          descriptionEn: null,
          durationMinutes: 20,
          price: 5,
          staffIds: [2],
        },
      ],
      staff: [
        { id: 1, displayName: 'Arben', color: '#b08d57' },
        { id: 2, displayName: 'Driton', color: '#4a6fa5' },
      ],
    },
    {
      id: 2,
      name: 'Femra',
      nameEn: 'Women',
      sortOrder: 2,
      services: [
        {
          id: 6,
          name: 'Larje dhe fëno',
          nameEn: 'Wash and blow-dry',
          description: null,
          descriptionEn: null,
          durationMinutes: 45,
          price: 15,
          staffIds: [3],
        },
      ],
      staff: [{ id: 3, displayName: 'Elira', color: '#a5574a' }],
    },
  ],
}

/** A free time on a June 2027 day (summer time, +02:00). */
export function slot(date: string, time: string, staffIds: number[] = [1, 2]): Slot {
  const [hours = 0, minutes = 0] = time.split(':').map(Number)
  const utc = new Date(`${date}T00:00:00Z`)
  utc.setUTCHours(hours - 2, minutes)
  return { startUtc: utc.toISOString(), startLocal: `${date}T${time}:00+02:00`, staffIds }
}

export function slotsResult(date: string, times: string[], serviceId = 1): SlotsResult {
  return {
    shopSlug: SLUG,
    serviceId,
    localDate: date,
    timeZone: shop.timeZone,
    staff: [],
    slots: times.map((time) => slot(date, time)),
  }
}

/** A booking for Tuesday 8 June 2027 at 10:00 with Arben, still changeable until 08:00 that day. */
export function appointment(overrides: Partial<AppointmentDetails> = {}): AppointmentDetails {
  return {
    appointmentId: 42,
    status: 'Booked',
    shopSlug: SLUG,
    shopName: shop.name,
    serviceId: 1,
    serviceName: 'Qethje',
    serviceNameEn: 'Haircut',
    staffId: 1,
    staffName: 'Arben',
    startLocal: '2027-06-08T10:00:00+02:00',
    endLocal: '2027-06-08T10:30:00+02:00',
    price: 8,
    notes: null,
    customerName: 'Besa Krasniqi',
    canChange: true,
    changeDeadlineLocal: '2027-06-08T08:00:00+02:00',
    ...overrides,
  }
}
