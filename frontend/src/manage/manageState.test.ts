import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { AppointmentDetails, PublicShop } from '../api/types'
import {
  applyChange,
  findService,
  hasEnded,
  resolveChange,
  staleBookingMessage,
  withoutChange,
} from './manageState'

// Open Monday to Saturday; Haircut (10) by Arben (1) and Driton (2), Shave (11) by Arben only.
const shop: PublicShop = {
  slug: 'test-shop',
  name: 'Test Shop',
  timeZone: 'Europe/Belgrade',
  phone: '+383 44 000 000',
  email: null,
  address: null,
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
  openingHours: (['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'] as const).map((dayOfWeek) => ({
    dayOfWeek,
    openTime: '09:00:00',
    closeTime: '18:00:00',
  })),
  departments: [
    {
      id: 1,
      name: 'Meshkuj',
      nameEn: 'Men',
      sortOrder: 1,
      services: [
        { id: 10, name: 'Prerje', nameEn: 'Haircut', description: null, descriptionEn: null, durationMinutes: 30, price: 8, staffIds: [1, 2] },
        { id: 11, name: 'Rruajtje', nameEn: 'Shave', description: null, descriptionEn: null, durationMinutes: 30, price: 10, staffIds: [1] },
      ],
      staff: [
        { id: 1, displayName: 'Arben', color: '#2563EB' },
        { id: 2, displayName: 'Driton', color: '#16A34A' },
      ],
    },
  ],
}

const appointment: AppointmentDetails = {
  appointmentId: 7,
  status: 'Booked',
  shopSlug: 'test-shop',
  shopName: 'Test Shop',
  serviceId: 10,
  serviceName: 'Prerje',
  serviceNameEn: 'Haircut',
  staffId: 2,
  staffName: 'Driton',
  startLocal: '2027-06-08T10:00:00+02:00',
  endLocal: '2027-06-08T10:30:00+02:00',
  price: 8,
  notes: null,
  customerName: 'Arta',
  canChange: true,
  changeDeadlineLocal: '2027-06-08T08:00:00+02:00',
}

const monday = '2027-06-07'
const params = (query: string) => new URLSearchParams(query)
const haircut = findService(shop, 10)

describe('resolveChange', () => {
  it('shows the booking without change parameters', () => {
    expect(resolveChange(params(''), shop, monday, appointment, haircut).view).toBe('overview')
  })

  it('walks from choosing to confirming, keeping the current stylist by default', () => {
    expect(resolveChange(params('change=1'), shop, monday, appointment, haircut)).toEqual({
      view: 'pickTime',
      staffId: 2,
      date: null,
      time: null,
    })
    expect(resolveChange(params('change=1&date=2027-06-09&time=11:15'), shop, monday, appointment, haircut)).toEqual({
      view: 'confirmChange',
      staffId: 2,
      date: '2027-06-09',
      time: '11:15',
    })
  })

  it('switches to anyone available, or forces it when the stylist no longer offers the service', () => {
    expect(resolveChange(params('change=1&staff=any'), shop, monday, appointment, haircut).staffId).toBeNull()
    const shave = findService(shop, 11)
    expect(resolveChange(params('change=1'), shop, monday, { ...appointment, serviceId: 11 }, shave).staffId).toBeNull()
  })

  it('ignores the change parameters when changing is not allowed or the service is not online', () => {
    const tooLate = { ...appointment, canChange: false }
    expect(resolveChange(params('change=1'), shop, monday, tooLate, haircut).view).toBe('overview')
    expect(resolveChange(params('change=1'), shop, monday, appointment, null).view).toBe('overview')
  })

  it('drops a closed or out-of-range date together with the time', () => {
    const sunday = resolveChange(params('change=1&date=2027-06-13&time=10:00'), shop, monday, appointment, haircut)
    expect(sunday).toMatchObject({ view: 'pickTime', date: null, time: null })
    const badTime = resolveChange(params('change=1&date=2027-06-09&time=25:00'), shop, monday, appointment, haircut)
    expect(badTime).toMatchObject({ view: 'pickTime', date: '2027-06-09', time: null })
  })
})

describe('applyChange', () => {
  it('clears the date and time when the stylist changes, unless they are set too', () => {
    const current = params('change=1&date=2027-06-09&time=11:15')
    expect(applyChange(current, { staff: 'any' }).toString()).toBe('change=1&staff=any')
    const keepDay = applyChange(current, { staff: 'any', date: '2027-06-09' })
    expect(Object.fromEntries(keepDay)).toEqual({ change: '1', staff: 'any', date: '2027-06-09' })
  })

  it('removes every change parameter when leaving, keeping others', () => {
    expect(withoutChange(params('utm_source=sms&change=1&staff=any&date=2027-06-09')).toString()).toBe('utm_source=sms')
  })
})

describe('staleBookingMessage', () => {
  const conflict = (code: string) => new ApiError(409, { status: 409, code })

  it('recognises the 409s that mean the booking changed meanwhile', () => {
    expect(staleBookingMessage(conflict('booking.cancel_too_late'))).toBe('error.tooLateNow')
    expect(staleBookingMessage(conflict('booking.change_too_late'))).toBe('error.tooLateNow')
    expect(staleBookingMessage(conflict('booking.changed_concurrently'))).toBe('error.changedConcurrently')
    expect(staleBookingMessage(conflict('booking.slot_taken'))).toBeNull()
    expect(staleBookingMessage(new Error('x'))).toBeNull()
  })
})

describe('hasEnded', () => {
  it('compares the end (with its offset) with now', () => {
    const end = '2027-06-08T10:30:00+02:00' // 08:30 UTC
    expect(hasEnded(end, Date.parse('2027-06-08T08:29:00Z'))).toBe(false)
    expect(hasEnded(end, Date.parse('2027-06-08T08:30:00Z'))).toBe(true)
  })
})
