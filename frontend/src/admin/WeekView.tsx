import { Fragment } from 'react'
import { Link } from 'react-router'
import { useAdmin, useAdminTexts } from './adminContext'
import { AppointmentBlock, Band, CalendarGrid, ColumnBackground, NowLine } from './CalendarGrid'
import { assignLanes, dayWindow, gapsBetween, intervalOn, minutesOf, rowCount, timeOf } from './calendarLayout'
import { useCalendarFilters, useCalendarLinks, useShopNow, visibleAppointments, visibleStaff } from './calendarState'
import { useAppointments, useTimeOff } from './queries'
import { addDays, dateRange, dayOfWeek, startOfWeek, wallClockTime, type IsoDate } from '../shared/dates'
import { formatDayParts, formatLongDate } from '../shared/format'

/**
 * Monday to Sunday, one column per day. With several staff members, overlapping appointments share the
 * column side by side (lanes), coloured per staff member. With one staff member chosen, their breaks and
 * time off are drawn too.
 */
export function WeekView({ date }: { date: IsoDate }) {
  const { setup } = useAdmin()
  const { t, count, language } = useAdminTexts()
  const filters = useCalendarFilters()
  const links = useCalendarLinks()
  const now = useShopNow()
  const days = dateRange(startOfWeek(date), 7)
  const from = days[0] ?? date
  const to = days[6] ?? date
  const appointmentsQuery = useAppointments(from, to)
  const timeOffQuery = useTimeOff(from, to)

  const appointments = visibleAppointments(appointmentsQuery.data ?? [], filters)
  const staff = visibleStaff(setup, filters, appointments)
  const single = filters.staffId !== null ? staff.find((s) => s.id === filters.staffId) ?? null : null

  const openingOf = (day: IsoDate) => setup.openingHours
    .filter((o) => o.dayOfWeek === dayOfWeek(day))
    .map((o) => ({ start: minutesOf(o.openTime), end: minutesOf(o.closeTime) }))
  const shiftsOf = (day: IsoDate) => staff.flatMap((s) => s.workingHours)
    .filter((w) => w.dayOfWeek === dayOfWeek(day))
    .map((w) => ({ start: minutesOf(w.startTime), end: minutesOf(w.endTime) }))
  const window = dayWindow([
    ...days.flatMap(openingOf),
    ...days.flatMap(shiftsOf),
    ...appointments.map((a) => ({ start: minutesOf(wallClockTime(a.startLocal)), end: minutesOf(wallClockTime(a.endLocal)) })),
  ])
  const rows = rowCount(window)

  const label = t('calendar.weekLabel', { from: formatLongDate(language, from), to: formatLongDate(language, addDays(from, 6)) })

  return (
    <div aria-busy={appointmentsQuery.isFetching} className="adm-view adm-view--week">
      <CalendarGrid window={window} columns={7} label={label}>
        {days.map((day, index) => {
          const column = index + 2
          const closed = openingOf(day).length === 0
          const ofDay = appointments.filter((a) => a.startLocal.startsWith(day))
          const lanes = assignLanes(ofDay.map((a) => ({
            appointment: a,
            start: minutesOf(wallClockTime(a.startLocal)),
            end: minutesOf(wallClockTime(a.endLocal)),
          })))
          const parts = formatDayParts(language, day)
          return (
            <Fragment key={day}>
              <div className={`adm-head adm-head--day${day === now.date ? ' adm-head--today' : ''}`} style={{ gridRow: 1, gridColumn: column }}>
                <Link to={links.day(day)} className="adm-head__link" aria-label={formatLongDate(language, day)}>
                  <span className="adm-head__weekday">{parts.weekday}</span>
                  <span className="adm-head__day">{parts.day}</span>
                </Link>
                <span className="adm-head__meta">
                  {closed ? t('calendar.closed') : count('calendar.count.one', 'calendar.count.other', ofDay.length)}
                </span>
              </div>
              <ColumnBackground
                column={column} window={window} rows={rows} closed={closed}
                onPick={(minutes) => { filters.openNewBooking({ staffId: single?.id ?? null, at: `${day}T${timeOf(minutes)}` }) }}
              />
              {single && !closed && gapsBetween(
                single.workingHours.filter((w) => w.dayOfWeek === dayOfWeek(day))
                  .map((w) => ({ start: minutesOf(w.startTime), end: minutesOf(w.endTime) })),
                window,
              ).map((gap) => <Band key={gap.start} interval={gap} window={window} column={column} kind="off" />)}
              {single && (timeOffQuery.data ?? []).filter((x) => x.staffId === single.id).map((x) => {
                const interval = intervalOn(day, x.startLocal, x.endLocal)
                return interval && <Band key={x.id} interval={interval} window={window} column={column} kind="timeoff" label={t('calendar.timeOff')} />
              })}
              {lanes.map(({ item, lane, lanes: total }) => (
                <AppointmentBlock key={item.appointment.id} appointment={item.appointment} window={window} column={column}
                  lane={{ lane, lanes: total }} onOpen={filters.openAppointment} />
              ))}
            </Fragment>
          )
        })}
        {days.includes(now.date) && (
          <NowLine minutes={now.minutes} window={window} columns={String(days.indexOf(now.date) + 2)} />
        )}
      </CalendarGrid>
    </div>
  )
}

