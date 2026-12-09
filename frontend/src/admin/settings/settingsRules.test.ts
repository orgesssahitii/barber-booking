import { describe, expect, it } from 'vitest'
import { ApiError } from '../../api/client'
import {
  checkRanges, hasErrors, newShift, parsePrice, serverFieldErrors, serviceBody, serviceForm, shopBody, shopForm, staffBody,
  staffForm, staffHasErrors, validateEmail, validateService, validateShop, validateStaff, type ServiceForm,
} from './settingsRules'

const validService: ServiceForm = {
  ...serviceForm(null, 1),
  name: 'Qethje',
  durationMinutes: '30',
  bufferAfterMinutes: '5',
  price: '8,50',
  staffIds: [1],
}
const staffDepartments = new Map([[1, [1]], [3, [2]]])

describe('parsePrice', () => {
  it.each([['8', 8], ['8.5', 8.5], ['8,50', 8.5], [' 12 ', 12]])('reads %s', (text, value) => {
    expect(parsePrice(text)).toBe(value)
  })
  it.each(['', 'abc', '8.555', '-1', '8,5,0'])('rejects %s', (text) => {
    expect(parsePrice(text)).toBeNull()
  })
})

describe('validateService', () => {
  it('accepts a normal service and sends cleaned values', () => {
    expect(hasErrors(validateService(validService, staffDepartments))).toBe(false)
    expect(serviceBody({ ...validService, nameEn: '  ' })).toMatchObject({ name: 'Qethje', nameEn: null, price: 8.5, durationMinutes: 30 })
  })

  it('names every broken field', () => {
    const errors = validateService({ ...validService, name: ' ', durationMinutes: '7', bufferAfterMinutes: 'x', price: '1.234' }, staffDepartments)
    expect(errors.name?.key).toBe('error.required')
    expect(errors.durationMinutes?.key).toBe('error.step5')
    expect(errors.bufferAfterMinutes?.key).toBe('error.number')
    expect(errors.price?.key).toBe('error.price')
  })

  it('only lets staff of the department offer the service', () => {
    expect(validateService({ ...validService, staffIds: [3] }, staffDepartments).staffIds?.key).toBe('error.staffDepartment')
  })
})

describe('checkRanges', () => {
  it('finds overlaps, backwards ranges and off-grid times', () => {
    expect(checkRanges([{ start: '09:00', end: '13:00' }, { start: '14:00', end: '18:00' }], 4)).toEqual({ each: [undefined, undefined] })
    expect(checkRanges([{ start: '09:00', end: '13:00' }, { start: '12:00', end: '18:00' }], 4).day?.key).toBe('error.overlap')
    expect(checkRanges([{ start: '13:00', end: '09:00' }], 4).each[0]?.key).toBe('error.timeOrder')
    expect(checkRanges([{ start: '09:07', end: '12:00' }], 4).each[0]?.key).toBe('error.step5')
  })
})

describe('validateStaff', () => {
  const serviceDepartment = new Map([[1, 1], [8, 2]])

  it('accepts a person with a split shift and sends server times', () => {
    const form = { ...staffForm(null), displayName: 'Gent', departmentIds: [1], serviceIds: [1],
      shifts: [newShift('Tuesday', '09:00', '13:00'), newShift('Tuesday', '14:00', '18:00')] }
    expect(staffHasErrors(validateStaff(form, serviceDepartment))).toBe(false)
    expect(staffBody(form).workingHours).toEqual([
      { dayOfWeek: 'Tuesday', startTime: '09:00:00', endTime: '13:00:00' },
      { dayOfWeek: 'Tuesday', startTime: '14:00:00', endTime: '18:00:00' },
    ])
  })

  it('marks the overlapping day, the bad colour and foreign services', () => {
    const form = { ...staffForm(null), displayName: 'Gent', color: 'blue', departmentIds: [1], serviceIds: [8],
      shifts: [newShift('Monday', '09:00', '13:00'), newShift('Monday', '12:00', '18:00')] }
    const errors = validateStaff(form, serviceDepartment)
    expect(errors.days.Monday?.key).toBe('error.overlap')
    expect(errors.fields.color?.key).toBe('error.color')
    expect(errors.fields.serviceIds?.key).toBe('error.serviceDepartment')
  })
})

describe('validateShop', () => {
  const settings = {
    id: 1, name: 'Olluri Hair', slug: 'olluri-hair', timeZone: 'Europe/Belgrade', slotIntervalMinutes: 15,
    cancellationCutoffHours: 2, reminderHours: 24, notifyMeOfOnlineBookings: true, phone: null, email: null, address: null,
    openingHours: [{ dayOfWeek: 'Monday' as const, openTime: '09:00:00', closeTime: '20:00:00' }],
  }

  it('reads the week from the server and sends only the open days', () => {
    const form = { ...shopForm(settings), cancellationCutoffHours: '24', reminderHours: '0' }
    expect(form.days.filter((d) => d.open).map((d) => d.day)).toEqual(['Monday'])
    expect(shopBody(form)).toEqual({
      slotIntervalMinutes: 15, cancellationCutoffHours: 24, reminderHours: 0, notifyMeOfOnlineBookings: true,
      openingHours: [{ dayOfWeek: 'Monday', openTime: '09:00:00', closeTime: '20:00:00' }],
    })
  })

  it('rejects a cutoff or reminder over 72 hours, a non-number and a day that closes before it opens', () => {
    const base = shopForm(settings)
    const form = {
      ...base,
      cancellationCutoffHours: '100',
      reminderHours: '73',
      days: base.days.map((d) => (d.day === 'Monday' ? { ...d, closeTime: '08:00' } : d)),
    }
    const errors = validateShop(form)
    expect(errors.fields.cancellationCutoffHours?.key).toBe('error.range')
    expect(errors.fields.reminderHours?.key).toBe('error.range')
    expect(validateShop({ ...base, reminderHours: 'a day' }).fields.reminderHours?.key).toBe('error.number')
    expect(errors.days.Monday?.key).toBe('error.timeOrder')
  })
})

describe('validateEmail', () => {
  it('needs something like an address', () => {
    expect(validateEmail('')?.key).toBe('error.required')
    expect(validateEmail('elira')?.key).toBe('error.email')
    expect(validateEmail(' elira@example.com ')).toBeUndefined()
  })
})

describe('serverFieldErrors', () => {
  it('maps server field names, also indexed ones, onto form fields', () => {
    const error = new ApiError(400, { errors: { 'workingHours[1].EndTime': ['x'], price: ['y'], unknown: ['z'] } })
    expect(serverFieldErrors(error, ['workingHours', 'price', 'name'])).toEqual({
      workingHours: { key: 'error.server' },
      price: { key: 'error.server' },
    })
    expect(serverFieldErrors(new ApiError(409, {}), ['price'])).toBeNull()
  })
})
