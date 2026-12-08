import { useRef, useState, type ReactNode } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, NetworkError } from '../../api/client'
import { createAppointment } from '../../api/publicApi'
import type { AppointmentConfirmation, Service, SlotsResult, StaffMember } from '../../api/types'
import { useApp } from '../../shared/appContext'
import type { IsoDate } from '../../shared/dates'
import { formatDuration, formatLongDate, formatPrice } from '../../shared/format'
import { useTexts, type TextKey } from '../../shared/i18n'
import { anyStaff } from '../bookingState'
import { detailsErrorsFromApi, hasErrors, type CustomerDetails, type DetailsErrors } from '../customerDetails'
import { slotsQuery } from '../queries'
import { SlotGroups } from '../SlotGroups'

interface SummaryStepProps {
  service: Service
  staff: typeof anyStaff | StaffMember
  date: IsoDate
  time: string
  details: CustomerDetails
  /** The honeypot's value from the details form (empty for people). */
  website: string
  onBooked: (confirmation: AppointmentConfirmation) => void
  /** The server rejected some details (400): back to the form with these errors. */
  onFixDetails: (errors: DetailsErrors) => void
  /** Another free time picked after a 409: stay here with the new time. */
  onPickTime: (time: string) => void
  /** Back to the date and time step. */
  onChooseOtherTime: () => void
}

/** What went wrong, decided from the error (see the cases in describeError). */
type Failure =
  | { kind: 'slotTaken'; slots: SlotsResult | null }
  | { kind: 'time' } // 400 on startLocal: in the past, too far ahead...
  | { kind: 'rateLimited' }
  | { kind: 'network' }
  | { kind: 'generic' }

export function SummaryStep(props: SummaryStepProps) {
  const { service, staff, date, time, details } = props
  const { api, config } = useApp()
  const { t, pick, language } = useTexts()
  const queryClient = useQueryClient()
  const [notice, setNotice] = useState('')

  // useMutation is TanStack Query's tool for requests that CHANGE data (POST). It tracks the request's
  // state (isPending, error, data) but, unlike useQuery, runs only when we call mutate().
  const booking = useMutation({
    mutationFn: async () => {
      const result = await createAppointment(api, config.shopSlug, {
        serviceId: service.id,
        staffId: staff === anyStaff ? null : staff.id,
        startLocal: `${date}T${time}`,
        customerName: details.name.trim(),
        customerPhone: details.phone.trim(),
        customerEmail: details.email.trim() || null,
        notes: details.notes.trim() || null,
        website: props.website,
      })
      // 202 without a body only happens when the honeypot was filled (a bot).
      if (!result) throw new Error('The booking was not confirmed.')
      return result
    },
    onSuccess: (confirmation) => {
      // Free times have changed: drop the cached ones so the next booking sees fresh data.
      void queryClient.invalidateQueries({ queryKey: ['slots'] })
      props.onBooked(confirmation)
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 409 && error.code === 'booking.slot_taken') {
        // The response carries the day's current free times: put them in the cache too, so the date
        // step shows the same fresh list.
        const fresh = availableSlotsOf(error)
        if (fresh) {
          queryClient.setQueryData(
            slotsQuery(api, config.shopSlug, { serviceId: service.id, staffId: staff === anyStaff ? null : staff.id, date })
              .queryKey,
            fresh,
          )
        }
      }
      if (error instanceof ApiError && error.status === 400) {
        const fieldErrors = detailsErrorsFromApi(error.fieldErrors)
        if (hasErrors(fieldErrors)) props.onFixDetails(fieldErrors)
      }
    },
  })

  function confirm() {
    if (booking.isPending) return // a second tap while sending must not book twice
    setNotice('')
    booking.mutate()
  }

  // After a pick from the 409 list, the list (and the focused button) disappears. Keyboard and screen
  // reader users would land at the top of the page: send them to the Confirm button instead.
  const focusConfirmOnMount = useRef(false)

  function pickTime(newTime: string) {
    focusConfirmOnMount.current = true
    booking.reset() // clears the error, so the summary shows normally again
    props.onPickTime(newTime)
    setNotice(t('slot.picked', { time: newTime }))
  }

  const failure = booking.isError ? describeError(booking.error) : null
  const staffName = staff === anyStaff ? t('summary.anyStaff') : staff.displayName

  const rows: [TextKey, string][] = [
    ['summary.service', `${pick(service.name, service.nameEn)} · ${formatDuration(language, service.durationMinutes)}`],
    ['summary.staff', staffName],
    ['summary.when', `${formatLongDate(language, date)} · ${time}`],
    ['summary.price', formatPrice(language, service.price)],
    ['summary.name', details.name.trim()],
    ['summary.phone', details.phone.trim()],
  ]
  if (details.email.trim()) rows.push(['summary.email', details.email.trim()])
  if (details.notes.trim()) rows.push(['summary.notes', details.notes.trim()])

  return (
    <div className="bb-summary-step">
      <dl className="bb-review">
        {rows.map(([label, value]) => (
          <div key={label} className="bb-review__row">
            <dt>{t(label)}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      <p className="bb-status">{t('summary.payAtShop')}</p>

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

      {/* The error messages bring their own buttons (other times, retry); otherwise: Confirm. */}
      {(!failure || failure.kind === 'rateLimited' || failure.kind === 'generic') && (
        <button
          type="button"
          className="bb-button bb-button--block"
          disabled={booking.isPending}
          aria-busy={booking.isPending}
          onClick={confirm}
          // A "ref callback": React calls it with the element when the button appears on the page.
          ref={(button) => {
            if (button && focusConfirmOnMount.current) {
              focusConfirmOnMount.current = false
              button.focus()
            }
          }}
        >
          {booking.isPending ? t('button.confirming') : t('button.confirm')}
        </button>
      )}
    </div>
  )
}

function availableSlotsOf(error: ApiError): SlotsResult | null {
  const slots = error.problem['availableSlots']
  return slots && typeof slots === 'object' && 'slots' in slots ? (slots as SlotsResult) : null
}

function describeError(error: Error): Failure {
  if (error instanceof NetworkError) return { kind: 'network' }
  if (!(error instanceof ApiError)) return { kind: 'generic' }
  if (error.status === 409 && error.code === 'booking.slot_taken') return { kind: 'slotTaken', slots: availableSlotsOf(error) }
  if (error.status === 429) return { kind: 'rateLimited' }
  if (error.status === 400 && 'startLocal' in error.fieldErrors) return { kind: 'time' }
  return { kind: 'generic' }
}

interface FailureMessageProps {
  failure: Failure
  date: IsoDate
  onPickTime: (time: string) => void
  onRetry: () => void
  onChooseOtherTime: () => void
}

function FailureMessage({ failure, date, onPickTime, onRetry, onChooseOtherTime }: FailureMessageProps) {
  const { t, language } = useTexts()

  switch (failure.kind) {
    case 'slotTaken': {
      const slots = failure.slots?.slots ?? []
      return (
        <Alert>
          <p>{slots.length > 0 ? t('error.slotTaken') : t('error.slotTaken.none')}</p>
          {slots.length > 0 && (
            <SlotGroups
              slots={slots}
              label={t('slots.label', { date: formatLongDate(language, date) })}
              onSelect={onPickTime}
            />
          )}
          <button type="button" className="bb-button bb-button--ghost" onClick={onChooseOtherTime}>
            {t('button.otherTime')}
          </button>
        </Alert>
      )
    }
    case 'time':
      return (
        <Alert>
          <p>{t('error.time')}</p>
          <button type="button" className="bb-button bb-button--ghost" onClick={onChooseOtherTime}>
            {t('button.otherTime')}
          </button>
        </Alert>
      )
    case 'rateLimited':
      return (
        <Alert>
          <p>{t('error.rateLimited')}</p>
        </Alert>
      )
    case 'network':
      return (
        <Alert>
          <p>{t('error.network')}</p>
          <button type="button" className="bb-button bb-button--ghost" onClick={onRetry}>
            {t('button.retry')}
          </button>
        </Alert>
      )
    case 'generic':
      return (
        <Alert>
          <p>{t('error.generic')}</p>
        </Alert>
      )
  }
}

/**
 * role="alert": screen readers read it out as soon as it appears. It also takes keyboard focus, because
 * it replaces the Confirm button that had it (otherwise focus would fall back to the top of the page).
 */
function Alert({ children }: { children: ReactNode }) {
  return (
    <div className="bb-alert" role="alert" tabIndex={-1} ref={focusOnMount}>
      {children}
    </div>
  )
}
/**
 * Defined outside the component so it is the same function on every render: React then calls it only
 * when the element appears (an inline arrow would be "new" each render and refocus every time).
 */
function focusOnMount(element: HTMLElement | null) {
  element?.focus()
}