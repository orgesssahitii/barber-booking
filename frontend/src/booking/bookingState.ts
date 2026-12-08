import type { Department, PublicShop, Service, Slot, StaffMember } from '../api/types'
import {
  addDays,
  dateRange,
  dayOfWeek,
  dayPartOf,
  isIsoDate,
  wallClockTime,
  type DayPart,
  type IsoDate,
} from '../shared/dates'

// Turns the query string into validated choices, and back. Pure functions (no React), so they are
// easy to unit-test. Anything in the URL that does not match the shop's data (an old link, a typo) is
// ignored, together with every choice after it, and the flow simply resumes at that step.

/** Query string names, in the order they are chosen. */
export const choiceParams = ['department', 'service', 'staff', 'date', 'time', 'review'] as const
export type ChoiceParam = (typeof choiceParams)[number]

export type StepId = 'department' | 'service' | 'staff' | 'datetime' | 'details' | 'summary'

/** All steps of the flow, for the progress indicator ("Step 2 of 6"). */
export const allSteps = ['department', 'service', 'staff', 'datetime', 'details', 'summary'] as const

/** How far ahead the date strip goes (the API allows 28 days; two weeks is plenty for a salon). */
export const bookableDays = 14

export const anyStaff = 'any'

export interface Selection {
  department: Department | null
  service: Service | null
  /** 'any' or the chosen staff member. */
  staff: typeof anyStaff | StaffMember | null
  /** null = not chosen yet; the date step then shows the first open day. */
  date: IsoDate | null
  /** "HH:mm" shop time. */
  time: string | null
  /** review=1: the details are filled in, show the summary. */
  review: boolean
}

export function bookableDates(today: IsoDate): IsoDate[] {
  return dateRange(today, bookableDays)
}

export function isOpenOn(shop: PublicShop, date: IsoDate): boolean {
  const day = dayOfWeek(date)
  return shop.openingHours.some((hours) => hours.dayOfWeek === day)
}

export function firstOpenDate(shop: PublicShop, today: IsoDate): IsoDate | null {
  return bookableDates(today).find((date) => isOpenOn(shop, date)) ?? null
}

/** The next open day after `date` within the bookable window, or null. */
export function nextOpenDate(shop: PublicShop, today: IsoDate, date: IsoDate): IsoDate | null {
  const last = addDays(today, bookableDays - 1)
  for (let next = addDays(date, 1); next <= last; next = addDays(next, 1)) {
    if (isOpenOn(shop, next)) return next
  }
  return null
}

/** Staff of the department who offer the service, in the order the shop lists them. */
export function staffForService(department: Department, service: Service): StaffMember[] {
  return department.staff.filter((member) => service.staffIds.includes(member.id))
}

/** Departments a customer can book: those with at least one service. */
export function bookableDepartments(shop: PublicShop): Department[] {
  return shop.departments.filter((department) => department.services.length > 0)
}

export function resolveSelection(shop: PublicShop, params: URLSearchParams, today: IsoDate): Selection {
  const selection: Selection = { department: null, service: null, staff: null, date: null, time: null, review: false }

  const department = bookableDepartments(shop).find((d) => String(d.id) === params.get('department'))
  if (!department) return selection
  selection.department = department

  const service = department.services.find((s) => String(s.id) === params.get('service'))
  if (!service) return selection
  selection.service = service

  const staffParam = params.get('staff')
  const staff =
    staffParam === anyStaff ? anyStaff : staffForService(department, service).find((m) => String(m.id) === staffParam)
  if (!staff) return selection
  selection.staff = staff

  const date = params.get('date')
  if (!isIsoDate(date) || !bookableDates(today).includes(date) || !isOpenOn(shop, date)) return selection
  selection.date = date

  const time = params.get('time')
  if (!time || !/^\d{2}:\d{2}$/.test(time)) return selection
  selection.time = time

  selection.review = params.get('review') === '1'
  return selection
}

export function currentStep(selection: Selection): StepId {
  if (!selection.department) return 'department'
  if (!selection.service) return 'service'
  if (!selection.staff) return 'staff'
  if (!selection.time) return 'datetime'
  if (!selection.review) return 'details'
  return 'summary'
}

export type ChoiceChanges = Partial<Record<ChoiceParam, string | null>>

/**
 * New query string after changing some choices. Changing a choice clears every later choice that is
 * not changed at the same time (a different service may not be offered by the chosen stylist).
 * Other parameters (e.g. utm_source) are kept.
 */
export function applyChoices(params: URLSearchParams, changes: ChoiceChanges): URLSearchParams {
  const next = new URLSearchParams(params)
  const changed = choiceParams.filter((name) => name in changes)
  const firstChanged = Math.min(...changed.map((name) => choiceParams.indexOf(name)))

  choiceParams.forEach((name, index) => {
    if (index > firstChanged && !(name in changes)) next.delete(name)
  })
  for (const name of changed) {
    const value = changes[name]
    if (value === null || value === undefined) next.delete(name)
    else next.set(name, value)
  }
  return next
}

const dayParts: DayPart[] = ['morning', 'afternoon', 'evening']

/** Slots (already in time order) -> Morning / Afternoon / Evening groups, leaving out empty groups. */
export function groupByDayPart(slots: Slot[]): { part: DayPart; times: string[] }[] {
  const times = slots.map((slot) => wallClockTime(slot.startLocal))
  return dayParts
    .map((part) => ({ part, times: times.filter((time) => dayPartOf(time) === part) }))
    .filter((group) => group.times.length > 0)
}

/** Going back from a step = clearing the choice that led to it. */
export const backChanges: Record<StepId, ChoiceChanges | null> = {
  department: null,
  service: { department: null },
  staff: { service: null },
  datetime: { staff: null },
  details: { time: null },
  summary: { review: null },
}
