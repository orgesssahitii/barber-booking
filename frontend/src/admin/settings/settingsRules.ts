import { ApiError, NetworkError } from '../../api/client'
import type { SaveServiceBody, SaveStaffBody, SettingsService, SettingsStaff, ShopSettings, UpdateShopSettingsBody } from '../../api/settingsTypes'
import type { StaffRole } from '../../api/staffTypes'
import type { DayOfWeekName } from '../../api/types'
import type { TextParams } from '../texts'
import type { SettingsTextKey } from './settingsTexts'

// The settings forms as plain data + the same rules the server checks (Application/Settings/*Validator).
// Checking here gives instant, translated messages; the server checks again, because a request can be
// sent without this page. Pure functions: unit-tested in settingsRules.test.ts.

/** An error to show next to a field: a text key and its parameters. */
export interface FieldError { key: SettingsTextKey; params?: TextParams }
export type FormErrors<F extends string> = Partial<Record<F, FieldError | undefined>>

/** Monday first, as the week starts in Kosovo. */
export const WEEK: DayOfWeekName[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
export const SLOT_INTERVALS = [5, 10, 15, 20, 30, 60] as const
export const MAX_CUTOFF_HOURS = 72
export const MAX_REMINDER_HOURS = 72
export const MAX_SHIFTS_PER_DAY = 4
export const MAX_PRICE = 10_000

// ---------- shared pieces ----------

/** "09:00:00" (server) -> "09:00" (time input). */
export const toInputTime = (time: string) => time.slice(0, 5)
/** "09:00" (time input) -> "09:00:00" (server TimeOnly). */
export const toApiTime = (time: string) => (time.length === 5 ? `${time}:00` : time)

function minutesOf(time: string): number | null {
  const match = /^(\d{2}):(\d{2})/.exec(time)
  if (!match) return null
  return Number(match[1]) * 60 + Number(match[2])
}

/** Whole number from a text field, or null. */
function wholeNumber(text: string): number | null {
  const trimmed = text.trim()
  return /^\d+$/.test(trimmed) ? Number(trimmed) : null
}

/** "8", "8.5", "8,50" -> 8.5. Albanian writes a decimal comma, so both are accepted. Null = not a price. */
export function parsePrice(text: string): number | null {
  const normalised = text.trim().replace(',', '.')
  if (!/^\d+(\.\d{1,2})?$/.test(normalised)) return null
  return Number(normalised)
}

function checkText(value: string, max: number, required: boolean): FieldError | undefined {
  const trimmed = value.trim()
  if (required && !trimmed) return { key: 'error.required' }
  if (trimmed.length > max) return { key: 'error.tooLong', params: { max } }
  return undefined
}

function checkMinutes(text: string, min: number, max: number): FieldError | undefined {
  const value = wholeNumber(text)
  if (value === null) return { key: 'error.number' }
  if (value < min || value > max) return { key: 'error.range', params: { min, max } }
  if (value % 5 !== 0) return { key: 'error.step5' }
  return undefined
}

/** Time ranges of one day (start/end "HH:mm"): order, 5-minute grid, no overlaps. Returns an error per range index. */
export function checkRanges(ranges: { start: string; end: string }[], max: number): { each: (FieldError | undefined)[]; day?: FieldError } {
  const each = ranges.map((r): FieldError | undefined => {
    const start = minutesOf(r.start)
    const end = minutesOf(r.end)
    if (start === null || end === null) return { key: 'error.required' }
    if (end <= start) return { key: 'error.timeOrder' }
    if (start % 5 !== 0 || end % 5 !== 0) return { key: 'error.step5' }
    return undefined
  })
  if (ranges.length > max) return { each, day: { key: 'error.tooManyShifts', params: { max } } }
  const sorted = ranges.map((r) => [minutesOf(r.start) ?? 0, minutesOf(r.end) ?? 0] as const).sort((a, b) => a[0] - b[0])
  const overlaps = sorted.some((r, i) => i > 0 && r[0] < (sorted[i - 1]?.[1] ?? 0))
  return overlaps ? { each, day: { key: 'error.overlap' } } : { each }
}

export const hasErrors = (errors: object) => Object.values(errors).some((e) => e !== undefined)

// ---------- services ----------

export interface ServiceForm {
  departmentId: number | null
  name: string
  nameEn: string
  description: string
  descriptionEn: string
  durationMinutes: string
  bufferAfterMinutes: string
  price: string
  showOnWebsite: boolean
  isActive: boolean
  staffIds: number[]
}

export type ServiceField = 'departmentId' | 'name' | 'nameEn' | 'description' | 'descriptionEn'
  | 'durationMinutes' | 'bufferAfterMinutes' | 'price' | 'staffIds'

export const SERVICE_FIELDS: ServiceField[] = ['departmentId', 'name', 'nameEn', 'description', 'descriptionEn',
  'durationMinutes', 'bufferAfterMinutes', 'price', 'staffIds']

export function serviceForm(service: SettingsService | null, departmentId: number | null): ServiceForm {
  if (!service) {
    return {
      departmentId, name: '', nameEn: '', description: '', descriptionEn: '',
      durationMinutes: '30', bufferAfterMinutes: '0', price: '', showOnWebsite: true, isActive: true, staffIds: [],
    }
  }
  return {
    departmentId: service.departmentId,
    name: service.name,
    nameEn: service.nameEn ?? '',
    description: service.description ?? '',
    descriptionEn: service.descriptionEn ?? '',
    durationMinutes: String(service.durationMinutes),
    bufferAfterMinutes: String(service.bufferAfterMinutes),
    price: String(service.price),
    showOnWebsite: service.showOnWebsite,
    isActive: service.isActive,
    staffIds: service.staffIds,
  }
}

/** staffDepartments: staff id -> the departments they work in (to check who may offer the service). */
export function validateService(form: ServiceForm, staffDepartments: Map<number, number[]>): FormErrors<ServiceField> {
  const price = parsePrice(form.price)
  return {
    departmentId: form.departmentId === null ? { key: 'error.department' } : undefined,
    name: checkText(form.name, 150, true),
    nameEn: checkText(form.nameEn, 100, false),
    description: checkText(form.description, 1000, false),
    descriptionEn: checkText(form.descriptionEn, 500, false),
    durationMinutes: checkMinutes(form.durationMinutes, 5, 480),
    bufferAfterMinutes: checkMinutes(form.bufferAfterMinutes, 0, 120),
    price: price === null || price > MAX_PRICE ? { key: 'error.price', params: { max: MAX_PRICE } } : undefined,
    staffIds: form.departmentId !== null
      && form.staffIds.some((id) => !(staffDepartments.get(id) ?? []).includes(form.departmentId ?? 0))
      ? { key: 'error.staffDepartment' }
      : undefined,
  }
}

/** Only called after validateService found nothing. */
export function serviceBody(form: ServiceForm): SaveServiceBody {
  const optional = (text: string) => text.trim() || null
  return {
    departmentId: form.departmentId ?? 0,
    name: form.name.trim(),
    nameEn: optional(form.nameEn),
    description: optional(form.description),
    descriptionEn: optional(form.descriptionEn),
    durationMinutes: Number(form.durationMinutes),
    bufferAfterMinutes: Number(form.bufferAfterMinutes),
    price: parsePrice(form.price) ?? 0,
    showOnWebsite: form.showOnWebsite,
    isActive: form.isActive,
    staffIds: form.staffIds,
  }
}

// ---------- staff ----------

export interface ShiftRow { key: string; day: DayOfWeekName; start: string; end: string }

export interface StaffForm {
  displayName: string
  role: StaffRole
  color: string
  isActive: boolean
  departmentIds: number[]
  serviceIds: number[]
  shifts: ShiftRow[]
}

/** Field names as the server reports them ("workingHours" for every shift problem). */
export type StaffField = 'displayName' | 'role' | 'color' | 'isActive' | 'departmentIds' | 'serviceIds' | 'workingHours'
export const STAFF_FIELDS: StaffField[] = ['displayName', 'role', 'color', 'isActive', 'departmentIds', 'serviceIds', 'workingHours']

let shiftKey = 0
export const newShift = (day: DayOfWeekName, start = '09:00', end = '17:00'): ShiftRow =>
  ({ key: `shift-${String(++shiftKey)}`, day, start, end })

export function staffForm(staff: SettingsStaff | null): StaffForm {
  if (!staff) {
    return {
      displayName: '', role: 'Staff', color: '#2563EB', isActive: true, departmentIds: [], serviceIds: [],
      shifts: WEEK.slice(0, 5).map((day) => newShift(day)),
    }
  }
  return {
    displayName: staff.displayName,
    role: staff.role,
    color: staff.color,
    isActive: staff.isActive,
    departmentIds: staff.departmentIds,
    serviceIds: staff.serviceIds,
    shifts: staff.workingHours.map((w) => newShift(w.dayOfWeek, toInputTime(w.startTime), toInputTime(w.endTime))),
  }
}

export interface StaffErrors {
  fields: FormErrors<StaffField>
  /** Per shift row (by key) and per day. */
  shifts: Record<string, FieldError | undefined>
  days: Partial<Record<DayOfWeekName, FieldError | undefined>>
}

/** serviceDepartment: service id -> its department. */
export function validateStaff(form: StaffForm, serviceDepartment: Map<number, number>): StaffErrors {
  const shifts: Record<string, FieldError | undefined> = {}
  const days: Partial<Record<DayOfWeekName, FieldError>> = {}
  for (const day of WEEK) {
    const rows = form.shifts.filter((s) => s.day === day)
    const result = checkRanges(rows, MAX_SHIFTS_PER_DAY)
    rows.forEach((row, i) => { shifts[row.key] = result.each[i] })
    if (result.day) days[day] = result.day
  }
  return {
    fields: {
      displayName: checkText(form.displayName, 100, true),
      color: /^#[0-9a-fA-F]{6}$/.test(form.color) ? undefined : { key: 'error.color' },
      serviceIds: form.serviceIds.some((id) => !form.departmentIds.includes(serviceDepartment.get(id) ?? -1))
        ? { key: 'error.serviceDepartment' }
        : undefined,
    },
    shifts,
    days,
  }
}

export const staffHasErrors = (errors: StaffErrors) =>
  hasErrors(errors.fields) || hasErrors(errors.shifts) || hasErrors(errors.days)

export function staffBody(form: StaffForm): SaveStaffBody {
  return {
    displayName: form.displayName.trim(),
    role: form.role,
    color: form.color.toUpperCase(),
    isActive: form.isActive,
    departmentIds: form.departmentIds,
    serviceIds: form.serviceIds,
    workingHours: form.shifts.map((s) => ({ dayOfWeek: s.day, startTime: toApiTime(s.start), endTime: toApiTime(s.end) })),
  }
}

export function validateEmail(email: string): FieldError | undefined {
  const trimmed = email.trim()
  if (!trimmed) return { key: 'error.required' }
  if (trimmed.length > 256 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed)) return { key: 'error.email' }
  return undefined
}

// ---------- shop ----------

export interface DayHours { day: DayOfWeekName; open: boolean; openTime: string; closeTime: string }

export interface ShopForm {
  slotIntervalMinutes: number
  cancellationCutoffHours: string
  reminderHours: string
  notifyMeOfOnlineBookings: boolean
  days: DayHours[]
}

export type ShopField = 'slotIntervalMinutes' | 'cancellationCutoffHours' | 'reminderHours' | 'openingHours'

export function shopForm(settings: ShopSettings): ShopForm {
  return {
    slotIntervalMinutes: settings.slotIntervalMinutes,
    cancellationCutoffHours: String(settings.cancellationCutoffHours),
    reminderHours: String(settings.reminderHours),
    notifyMeOfOnlineBookings: settings.notifyMeOfOnlineBookings,
    days: WEEK.map((day) => {
      const hours = settings.openingHours.find((o) => o.dayOfWeek === day)
      return hours
        ? { day, open: true, openTime: toInputTime(hours.openTime), closeTime: toInputTime(hours.closeTime) }
        : { day, open: false, openTime: '09:00', closeTime: '18:00' }
    }),
  }
}

export interface ShopErrors { fields: FormErrors<ShopField>; days: Partial<Record<DayOfWeekName, FieldError>> }

export function validateShop(form: ShopForm): ShopErrors {
  const days: Partial<Record<DayOfWeekName, FieldError>> = {}
  for (const d of form.days.filter((x) => x.open)) {
    const error = checkRanges([{ start: d.openTime, end: d.closeTime }], 1).each[0]
    if (error) days[d.day] = error
  }
  const cutoff = wholeNumber(form.cancellationCutoffHours)
  const reminder = wholeNumber(form.reminderHours)
  return {
    fields: {
      slotIntervalMinutes: (SLOT_INTERVALS as readonly number[]).includes(form.slotIntervalMinutes)
        ? undefined
        : { key: 'error.range', params: { min: 5, max: 60 } },
      cancellationCutoffHours: cutoff === null
        ? { key: 'error.number' }
        : cutoff > MAX_CUTOFF_HOURS ? { key: 'error.range', params: { min: 0, max: MAX_CUTOFF_HOURS } } : undefined,
      reminderHours: reminder === null
        ? { key: 'error.number' }
        : reminder > MAX_REMINDER_HOURS ? { key: 'error.range', params: { min: 0, max: MAX_REMINDER_HOURS } } : undefined,
    },
    days,
  }
}

export function shopBody(form: ShopForm): UpdateShopSettingsBody {
  return {
    slotIntervalMinutes: form.slotIntervalMinutes,
    cancellationCutoffHours: Number(form.cancellationCutoffHours),
    reminderHours: Number(form.reminderHours),
    notifyMeOfOnlineBookings: form.notifyMeOfOnlineBookings,
    openingHours: form.days.filter((d) => d.open)
      .map((d) => ({ dayOfWeek: d.day, openTime: toApiTime(d.openTime), closeTime: toApiTime(d.closeTime) })),
  }
}

// ---------- server answers ----------

/**
 * A 400 from the server, mapped onto the form's fields. The server names fields as the request did
 * ("price", "workingHours[2].EndTime"): a field matches by its name as prefix. Its English message is not
 * shown; the field gets a translated "not accepted" note instead.
 */
export function serverFieldErrors<F extends string>(error: unknown, fields: readonly F[]): FormErrors<F> | null {
  if (!(error instanceof ApiError) || error.status !== 400) return null
  const result: FormErrors<F> = {}
  for (const name of Object.keys(error.fieldErrors)) {
    const field = fields.find((f) => name === f || name.startsWith(`${f}[`) || name.startsWith(`${f}.`))
    if (field) result[field] = { key: 'error.server' }
  }
  return hasErrors(result) ? result : null
}

/** A general message for an error that belongs to no field. */
export function generalErrorKey(error: unknown): SettingsTextKey {
  return error instanceof NetworkError ? 'error.network' : 'error.generic'
}
