import { describe, expect, it } from 'vitest'
import type { PublicShop, Slot } from '../api/types'
import {
  applyChoices,
  currentStep,
  firstOpenDate,
  groupByDayPart,
  nextOpenDate,
  resolveSelection,
  staffForService,
} from './bookingState'

// A small shop: open Monday to Saturday, one department, two services, two staff.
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

const monday = '2027-06-07'
const params = (query: string) => new URLSearchParams(query)

describe('resolveSelection', () => {
  it('starts at the department step with an empty query string', () => {
    const selection = resolveSelection(shop, params(''), monday)
    expect(currentStep(selection)).toBe('department')
  })

  it('walks through the steps as choices are added', () => {
    expect(currentStep(resolveSelection(shop, params('department=1'), monday))).toBe('service')
    expect(currentStep(resolveSelection(shop, params('department=1&service=10'), monday))).toBe('staff')
    expect(currentStep(resolveSelection(shop, params('department=1&service=10&staff=any'), monday))).toBe('datetime')
    expect(
      currentStep(resolveSelection(shop, params('department=1&service=10&staff=2&date=2027-06-08&time=10:00'), monday)),
    ).toBe('details')
    expect(
      currentStep(
        resolveSelection(shop, params('department=1&service=10&staff=2&date=2027-06-08&time=10:00&review=1'), monday),
      ),
    ).toBe('summary')
  })

  it('ignores review without a valid time', () => {
    const selection = resolveSelection(shop, params('department=1&service=10&staff=2&date=2027-06-08&review=1'), monday)
    expect(selection.review).toBe(false)
    expect(currentStep(selection)).toBe('datetime')
  })

  it('ignores a choice that does not fit, and everything after it', () => {
    // Driton (2) does not shave (11): back to the staff step, date and time dropped.
    const selection = resolveSelection(shop, params('department=1&service=11&staff=2&date=2027-06-08&time=10:00'), monday)
    expect(selection.staff).toBeNull()
    expect(selection.date).toBeNull()
    expect(currentStep(selection)).toBe('staff')
  })

  it('drops dates that are closed, in the past or too far ahead', () => {
    const base = 'department=1&service=10&staff=any&date='
    expect(resolveSelection(shop, params(base + '2027-06-13'), monday).date).toBeNull() // Sunday
    expect(resolveSelection(shop, params(base + '2027-06-06'), monday).date).toBeNull() // yesterday
    expect(resolveSelection(shop, params(base + '2027-06-21'), monday).date).toBeNull() // 15th day
    expect(resolveSelection(shop, params(base + '2027-06-19'), monday).date).toBe('2027-06-19')
  })
})

describe('applyChoices', () => {
  it('clears later choices when an earlier one changes and keeps unrelated parameters', () => {
    const next = applyChoices(params('utm_source=fb&department=1&service=10&staff=2&date=2027-06-08&time=10:00'), {
      service: '11',
    })
    expect(next.toString()).toBe('utm_source=fb&department=1&service=11')
  })

  it('sets several choices at once without clearing them', () => {
    const next = applyChoices(params('department=1&service=10&staff=any'), { date: '2027-06-08', time: '10:00' })
    expect(next.toString()).toBe('department=1&service=10&staff=any&date=2027-06-08&time=10%3A00')
  })

  it('a new time clears the review flag', () => {
    const next = applyChoices(params('department=1&service=10&staff=any&date=2027-06-08&time=10:00&review=1'), {
      time: '11:00',
    })
    expect(next.get('review')).toBeNull()
  })

  it('removes a choice set to null (going back)', () => {
    expect(applyChoices(params('department=1&service=10'), { service: null }).toString()).toBe('department=1')
  })
})

describe('dates the shop is open', () => {
  it('finds the first and the next open day, skipping Sundays', () => {
    expect(firstOpenDate(shop, '2027-06-13')).toBe('2027-06-14') // Sunday -> Monday
    expect(nextOpenDate(shop, monday, '2027-06-12')).toBe('2027-06-14') // Saturday -> Monday
    expect(nextOpenDate(shop, monday, '2027-06-19')).toBeNull() // end of the two weeks
  })
})

describe('staffForService', () => {
  it('lists only the staff who offer the service', () => {
    const [department] = shop.departments
    const shave = department?.services.find((s) => s.id === 11)
    if (!department || !shave) throw new Error('test data')
    expect(staffForService(department, shave).map((s) => s.displayName)).toEqual(['Arben'])
  })
})

describe('groupByDayPart', () => {
  it('groups times into morning, afternoon and evening and leaves out empty groups', () => {
    const slot = (time: string): Slot => ({ startUtc: '', startLocal: `2027-06-08T${time}:00+02:00`, staffIds: [1] })
    expect(groupByDayPart([slot('09:00'), slot('11:30'), slot('17:15')])).toEqual([
      { part: 'morning', times: ['09:00', '11:30'] },
      { part: 'evening', times: ['17:15'] },
    ])
  })
})
