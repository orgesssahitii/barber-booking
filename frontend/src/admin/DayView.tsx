import type { CSSProperties, ReactNode } from 'react'
import { useAdmin, useAdminTexts } from './adminContext'
import { AppointmentBlock, Band, CalendarGrid, ColumnBackground, NowLine } from './CalendarGrid'
import { dayWindow, gapsBetween, intervalOn, minutesOf, rowCount, timeOf, type Interval } from './calendarLayout'
import { useCalendarFilters, useShopNow, visibleAppointments, visibleStaff } from './calendarState'
import { useAppointments, useTimeOff } from './queries'
import { dayOfWeek, wallClockTime, type IsoDate } from '../shared/dates'
import { formatLongDate } from '../shared/format'

/** One day, one column per staff member. */
export function DayView({ date }: { date: IsoDate }) {
  const { setup } = useAdmin()
  const { t, count, language } = useAdminTexts()
  const filters = useCalendarFilters()
  const now = useShopNow()
  const appointmentsQuery = useAppointments(date, date)
  const timeOffQuery = useTimeOff(date, date)

  const appointments = visibleAppointments(appointmentsQuery.data ?? [], filters)
  const columns = visibleStaff(setup, filters, appointments)
  const weekday = dayOfWeek(date)
  const opening = setup.openingHours
    .filter((o) => o.dayOfWeek === weekday)
    .map((o) => ({ start: minutesOf(o.openTime), end: minutesOf(o.closeTime) }))
  const shiftsOf = (staffId: number): Interval[] =>
    (setup.staff.find((s) => s.id === staffId)?.workingHours ?? [])
      .filter((w) => w.dayOfWeek === weekday)
      .map((w) => ({ start: minutesOf(w.startTime), end: minutesOf(w.endTime) }))
  const appointmentIntervals = appointments.map((a) => ({
    start: minutesOf(wallClockTime(a.startLocal)), end: minutesOf(wallClockTime(a.endLocal)),
  }))
  // Time off is left out on purpose: a whole-day absence would stretch the window to midnight.
  const window = dayWindow([...opening, ...columns.flatMap((s) => shiftsOf(s.id)), ...appointmentIntervals])
  const rows = rowCount(window)
  const closed = opening.length === 0

  if (columns.length === 0) return <p className="adm-empty">{t('calendar.noStaff')}</p>

  return (
    <div aria-busy={appointmentsQuery.isFetching} className="adm-view">
      {closed && <p className="adm-day-note">{t('calendar.closed')}</p>}
      <CalendarGrid window={window} columns={columns.length} label={t('calendar.label', { date: formatLongDate(language, date) })}>
        {columns.map((staff, index) => {
          const column = index + 2
          const own = appointments.filter((a) => a.staffId === staff.id)
          const timeOff = (timeOffQuery.data ?? []).filter((x) => x.staffId === staff.id)
          return (
            <StaffColumn
              key={staff.id}
              date={date}
              staffId={staff.id}
              column={column}
              rows={rows}
              window={window}
              closed={closed}
              shifts={shiftsOf(staff.id)}
              header={
                <>
                  <span className="adm-head__dot" style={{ '--staff-color': staff.color } as CSSProperties} />
                  <span className="adm-head__name">{staff.displayName}</span>
                  <span className="adm-head__meta">{count('calendar.count.one', 'calendar.count.other', own.length)}</span>
                </>
              }
              addLabel={t('calendar.addAt', { staff: staff.displayName })}
            >
              {timeOff.map((x) => {
                const interval = intervalOn(date, x.startLocal, x.endLocal)
                return interval && (
                  <Band key={x.id} interval={interval} window={window} column={column} kind="timeoff"
                    label={x.reason ? `${t('calendar.timeOff')} · ${x.reason}` : t('calendar.timeOff')} />
                )
              })}
              {own.map((a) => (
                <AppointmentBlock key={a.id} appointment={a} window={window} column={column} onOpen={filters.openAppointment} />
              ))}
            </StaffColumn>
          )
        })}
        {now.date === date && <NowLine minutes={now.minutes} window={window} columns="2 / -1" />}
      </CalendarGrid>
    </div>
  )
}

function StaffColumn({ date, staffId, column, rows, window, closed, shifts, header, addLabel, children }: {
  date: IsoDate
  staffId: number
  column: number
  rows: number
  window: Interval
  closed: boolean
  shifts: Interval[]
  header: ReactNode
  addLabel: string
  children: ReactNode
}) {
  const { t } = useAdminTexts()
  const filters = useCalendarFilters()
  const open = (minutes?: number) => {
    filters.openNewBooking({ staffId, at: minutes === undefined ? null : `${date}T${timeOf(minutes)}` })
  }
  return (
    <>
      <div className="adm-head" style={{ gridRow: 1, gridColumn: column }}>
        {header}
        <button type="button" className="adm-icon-btn adm-head__add" aria-label={addLabel} title={addLabel} onClick={() => { open() }}>+</button>
      </div>
      <ColumnBackground column={column} window={window} rows={rows} closed={closed} onPick={open} />
      {!closed && gapsBetween(shifts, window).map((gap) => (
        <Band key={gap.start} interval={gap} window={window} column={column} kind="off"
          label={gap.end - gap.start >= 60 ? t('calendar.notWorking') : undefined} />
      ))}
      {children}
    </>
  )
}
