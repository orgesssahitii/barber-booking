import type { CSSProperties, MouseEvent, ReactNode } from 'react'
import type { StaffAppointment } from '../api/staffTypes'
import { wallClockTime } from '../shared/dates'
import { useAdmin, useAdminTexts } from './adminContext'
import {
  gridRowValue, gridRows, minuteAtOffset, minutesOf, rowCount, timeOf, type Interval,
} from './calendarLayout'

// Building blocks shared by the day and week views. Both are one CSS grid (see calendarLayout.ts):
// column 1 = times, then one column per staff member (day) or per day (week); row 1 = headers.

export function CalendarGrid({ window, columns, label, children }: {
  window: Interval
  columns: number
  label: string
  children: ReactNode
}) {
  const style = {
    '--adm-cols': columns,
    gridTemplateColumns: `var(--adm-gutter) repeat(${columns}, minmax(var(--adm-col-min), 1fr))`,
    gridTemplateRows: `var(--adm-head) repeat(${rowCount(window)}, var(--adm-row))`,
  } as CSSProperties
  const hours: number[] = []
  for (let m = window.start; m < window.end; m += 60) hours.push(m)

  return (
    <div className="adm-scroll">
      <div className="adm-grid" style={style} role="group" aria-label={label}>
        <div className="adm-corner" style={{ gridRow: 1, gridColumn: 1 }} />
        {hours.map((m) => {
          const placement = gridRows({ start: m, end: m + 60 }, window)
          return placement && (
            <div key={m} className={m === window.start ? 'adm-hour adm-hour--first' : 'adm-hour'} style={{ gridRow: gridRowValue(placement), gridColumn: 1 }} aria-hidden="true">
              {timeOf(m)}
            </div>
          )
        })}
        {children}
      </div>
    </div>
  )
}

/**
 * The empty background of a column. A click (or tap) on it starts a booking at that time; keyboard users
 * have the "+" button in the column header and the N shortcut instead, so this is not a tab stop.
 */
export function ColumnBackground({ column, window, rows, closed, onPick }: {
  column: number
  window: Interval
  rows: number
  closed?: boolean
  onPick: (minutes: number) => void
}) {
  const { setup } = useAdmin()
  const onClick = (event: MouseEvent<HTMLDivElement>) => {
    const rect = event.currentTarget.getBoundingClientRect()
    onPick(minuteAtOffset(event.clientY - rect.top, rect.height, window, setup.shop.slotIntervalMinutes))
  }
  return (
    <div
      className={`adm-col${closed ? ' adm-col--closed' : ''}`}
      style={{ gridRow: `2 / span ${rows}`, gridColumn: column }}
      onClick={onClick}
      aria-hidden="true"
    />
  )
}

/** A grey or striped band (not working, time off) that clicks pass through. */
export function Band({ interval, window, column, kind, label }: {
  interval: Interval
  window: Interval
  column: number
  kind: 'off' | 'timeoff'
  label?: string | undefined
}) {
  const placement = gridRows(interval, window)
  if (!placement) return null
  return (
    <div className={`adm-band adm-band--${kind}`} style={{ gridRow: gridRowValue(placement), gridColumn: column }}>
      {label && <span>{label}</span>}
    </div>
  )
}

export function NowLine({ minutes, window, columns }: { minutes: number; window: Interval; columns: string }) {
  const { t } = useAdminTexts()
  const placement = gridRows({ start: minutes, end: minutes + 1 }, window)
  if (!placement) return null
  return (
    <div className="adm-now" style={{ gridRow: placement.row, gridColumn: columns }} role="presentation">
      <span className="adm-visually-hidden">{t('calendar.now')} {timeOf(minutes)}</span>
    </div>
  )
}

/** One appointment; a button that opens the details panel. Its clean-up buffer is drawn as a light tail. */
export function AppointmentBlock({ appointment, window, column, lane, onOpen }: {
  appointment: StaffAppointment
  window: Interval
  column: number
  lane?: { lane: number; lanes: number }
  onOpen: (id: number) => void
}) {
  const { t, pick } = useAdminTexts()
  const { staffById, serviceById } = useAdmin()
  const start = minutesOf(wallClockTime(appointment.startLocal))
  const end = minutesOf(wallClockTime(appointment.endLocal))
  const placement = gridRows({ start, end }, window)
  if (!placement) return null

  const buffer = serviceById.get(appointment.serviceId)?.bufferAfterMinutes ?? 0
  const bufferPlacement = buffer > 0 ? gridRows({ start: end, end: end + buffer }, window) : null
  const color = staffById.get(appointment.staffId)?.color ?? '#888888'
  const laneStyle: CSSProperties = lane && lane.lanes > 1
    ? { width: `calc((100% - 4px) / ${lane.lanes})`, marginLeft: `calc((100% - 4px) / ${lane.lanes} * ${lane.lane})` }
    : {}
  const short = placement.span <= 4 // 20 minutes or less: one line
  const service = pick(appointment.serviceName, appointment.serviceNameEn)
  const time = `${wallClockTime(appointment.startLocal)}–${wallClockTime(appointment.endLocal)}`

  return (
    <>
      {bufferPlacement && (
        <div className="adm-buffer" style={{ gridRow: gridRowValue(bufferPlacement), gridColumn: column, ...laneStyle }} aria-hidden="true" />
      )}
      <button
        type="button"
        className={`adm-appt adm-appt--${appointment.status.toLowerCase()}${short ? ' adm-appt--short' : ''}`}
        style={{ gridRow: gridRowValue(placement), gridColumn: column, '--staff-color': color, ...laneStyle } as CSSProperties}
        onClick={() => { onOpen(appointment.id) }}
        aria-label={`${time}, ${appointment.customerName}, ${service}, ${appointment.staffName}, ${t(`status.${appointment.status}`)}`}
      >
        <span className="adm-appt__time">{time}</span>
        <span className="adm-appt__name">{appointment.customerName}</span>
        {!short && <span className="adm-appt__service">{service}</span>}
        {appointment.source === 'Online' && <span className="adm-appt__tag">{t('source.Online')}</span>}
        {appointment.status !== 'Booked' && <span className="adm-appt__tag">{t(`status.${appointment.status}`)}</span>}
      </button>
    </>
  )
}
