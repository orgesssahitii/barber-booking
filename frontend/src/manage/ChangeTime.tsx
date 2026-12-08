import { useRef, useState, type ReactNode, type Ref } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { rescheduleAppointment } from '../api/publicApi'
import type { AppointmentDetails, PublicShop, Service } from '../api/types'
import { FailureMessage } from '../booking/BookingFailure'
import { availableSlotsOf, describeError } from '../booking/bookingErrors'
import { anyStaff } from '../booking/bookingState'
import { appointmentQuery, slotsQuery } from '../booking/queries'
import { DateTimeStep } from '../booking/steps/DateTimeStep'
import { useApp } from '../shared/appContext'
import type { IsoDate } from '../shared/dates'
import { formatLongDate, formatWhen } from '../shared/format'
import { useTexts, type TextKey } from '../shared/i18n'
import { canKeepStaff, staleBookingMessage, type ChangeSelection } from './manageState'

interface SectionProps {
  headingRef: Ref<HTMLHeadingElement>
  onBack: () => void
}

/** Back button + heading + the booking being moved, around both change views. */
function ChangeSection({ title, headingRef, onBack, appointment, children }: SectionProps & {
  title: string
  appointment: AppointmentDetails
  children: ReactNode
}) {
  const { t, pick, language } = useTexts()
  return (
    <section className="bb-step" aria-labelledby="bb-step-title">
      <div className="bb-step__bar">
        <button type="button" className="bb-back" onClick={onBack}>
          <span aria-hidden="true">←</span> {t('button.back')}
        </button>
      </div>
      <h2 id="bb-step-title" className="bb-title" tabIndex={-1} ref={headingRef}>
        {title}
      </h2>
      <p className="bb-summary">
        <span>{pick(appointment.serviceName, appointment.serviceNameEn)}</span>
        <span>
          {t('change.from')}: {formatWhen(language, appointment.startLocal)}
        </span>
      </p>
      {children}
    </section>
  )
}

interface PickTimeProps extends SectionProps {
  shop: PublicShop
  today: IsoDate
  appointment: AppointmentDetails
  service: Service
  selection: ChangeSelection
  /** "any" or null (= the current stylist). */
  onSelectStaff: (staff: typeof anyStaff | null) => void
  onSelectDate: (date: IsoDate) => void
  onSelectTime: (date: IsoDate, time: string) => void
}

/** Choosing the new time: the same date strip and time buttons as the booking flow. */
export function PickTime(props: PickTimeProps) {
  const { appointment, service, selection } = props
  const { t } = useTexts()
  const keepAllowed = canKeepStaff(service, appointment)

  return (
    <ChangeSection {...props} title={t('change.title')}>
      {keepAllowed && (
        // Two toggle buttons (aria-pressed): screen readers say "With Arben, toggle button, pressed".
        <div className="bb-toggle" role="group" aria-label={t('change.staff.label')}>
          <button
            type="button"
            className="bb-toggle__option"
            aria-pressed={selection.staffId !== null}
            onClick={() => { props.onSelectStaff(null) }}
          >
            {t('change.staff.current', { name: appointment.staffName })}
          </button>
          <button
            type="button"
            className="bb-toggle__option"
            aria-pressed={selection.staffId === null}
            onClick={() => { props.onSelectStaff(anyStaff) }}
          >
            {t('staff.any')}
          </button>
        </div>
      )}

      <DateTimeStep
        shop={props.shop}
        today={props.today}
        serviceId={service.id}
        staffId={selection.staffId}
        date={selection.date}
        onSelectDate={props.onSelectDate}
        onSelectTime={props.onSelectTime}
      />
    </ChangeSection>
  )
}

interface ConfirmChangeProps extends SectionProps {
  appointment: AppointmentDetails
  staffId: number | null
  date: IsoDate
  time: string
  /** Saved: back to the booking with this success message. */
  onDone: (message: string) => void
  /** The booking itself changed meanwhile (too late, cancelled...): back to it with this message. */
  onStale: (message: string) => void
  onPickTime: (time: string) => void
  onChooseOtherTime: () => void
}

/** Old time -> new time, and the button that moves the booking. Errors as in the booking summary. */
export function ConfirmChange(props: ConfirmChangeProps) {
  const { appointment, staffId, date, time } = props
  const { api, config } = useApp()
  const { t, language } = useTexts()
  const queryClient = useQueryClient()
  const [notice, setNotice] = useState('')
  const token = config.manageToken ?? ''
  const focusConfirmOnMount = useRef(false)

  const reschedule = useMutation({
    mutationFn: () => rescheduleAppointment(api, token, { startLocal: `${date}T${time}`, staffId }),
    onSuccess: (updated) => {
      queryClient.setQueryData(appointmentQuery(api, token).queryKey, updated)
      void queryClient.invalidateQueries({ queryKey: ['slots'] })
      props.onDone(t('change.done', { when: formatWhen(language, updated.startLocal) }))
    },
    onError: (error) => {
      const stale = staleBookingMessage(error)
      if (stale) {
        void queryClient.invalidateQueries({ queryKey: appointmentQuery(api, token).queryKey })
        props.onStale(t(stale))
        return
      }
      if (error instanceof ApiError && error.status === 409 && error.code === 'booking.slot_taken') {
        const fresh = availableSlotsOf(error)
        if (fresh) {
          queryClient.setQueryData(
            slotsQuery(api, config.shopSlug, { serviceId: appointment.serviceId, staffId, date, manageToken: token })
              .queryKey,
            fresh,
          )
        }
      }
    },
  })

  function confirm() {
    if (reschedule.isPending) return
    setNotice('')
    reschedule.mutate()
  }

  function pickTime(newTime: string) {
    focusConfirmOnMount.current = true
    reschedule.reset()
    props.onPickTime(newTime)
    setNotice(t('slot.picked', { time: newTime }))
  }

  // A stale-booking error navigates away (onStale); everything else is shown here.
  const failure = reschedule.isError && !staleBookingMessage(reschedule.error) ? describeError(reschedule.error) : null

  const rows: [TextKey, string][] = [
    ['summary.staff', staffId === null ? t('summary.anyStaff') : appointment.staffName],
    ['change.from', formatWhen(language, appointment.startLocal)],
    ['change.to', `${formatLongDate(language, date)} · ${time}`],
  ]

  return (
    <ChangeSection {...props} title={t('change.confirm.title')}>
      <dl className="bb-review">
        {rows.map(([label, value]) => (
          <div key={label} className="bb-review__row">
            <dt>{t(label)}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>

      <p className="bb-visually-hidden" aria-live="polite">
        {notice}
      </p>

      {failure && (
        <FailureMessage
          failure={failure}
          date={date}
          onPickTime={pickTime}
          onRetry={confirm}
          onChooseOtherTime={props.onChooseOtherTime}
        />
      )}

      {(!failure || failure.kind === 'rateLimited' || failure.kind === 'generic') && (
        <button
          type="button"
          className="bb-button bb-button--block"
          disabled={reschedule.isPending}
          aria-busy={reschedule.isPending}
          onClick={confirm}
          ref={(button) => {
            if (button && focusConfirmOnMount.current) {
              focusConfirmOnMount.current = false
              button.focus()
            }
          }}
        >
          {reschedule.isPending ? t('button.changing') : t('button.confirmChange')}
        </button>
      )}
    </ChangeSection>
  )
}
