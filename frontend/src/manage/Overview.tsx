import { useId, useRef, type Ref } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, NetworkError } from '../api/client'
import { cancelAppointment } from '../api/publicApi'
import type { AppointmentDetails, PublicShop, Service } from '../api/types'
import { Alert } from '../booking/Alert'
import { appointmentQuery } from '../booking/queries'
import { useApp } from '../shared/appContext'
import { formatPrice, formatWhen, phoneHref } from '../shared/format'
import { useTexts, type TextKey } from '../shared/i18n'
import { hasEnded, staleBookingMessage } from './manageState'

export interface Notice {
  kind: 'success' | 'error'
  text: string
}

interface OverviewProps {
  shop: PublicShop
  appointment: AppointmentDetails
  /** The booked service as offered online; null = it cannot be moved online. */
  service: Service | null
  notice: Notice | null
  noticeRef: Ref<HTMLParagraphElement>
  headingRef: Ref<HTMLHeadingElement>
  onChangeTime: () => void
  onNotice: (notice: Notice) => void
}

/** The booking, and what can still be done with it. */
export function Overview({
  shop,
  appointment,
  service,
  notice,
  noticeRef,
  headingRef,
  onChangeTime,
  onNotice,
}: OverviewProps) {
  const { config } = useApp()
  const { t, pick, language } = useTexts()

  const isBooked = appointment.status === 'Booked'
  const isPast = appointment.status === 'Completed' || appointment.status === 'NoShow' || hasEnded(appointment.endLocal)
  // Inside a sentence: Albanian weekdays are lowercase there ("deri më e hënë, 21 dhjetor"); English keeps capitals.
  const deadlineText = formatWhen(language, appointment.changeDeadlineLocal)
  const deadline = language === 'sq' ? deadlineText.charAt(0).toLowerCase() + deadlineText.slice(1) : deadlineText

  const rows: [TextKey, string][] = [
    ['summary.service', pick(appointment.serviceName, appointment.serviceNameEn)],
    ['summary.staff', appointment.staffName],
    ['summary.when', formatWhen(language, appointment.startLocal)],
    ['summary.price', formatPrice(language, appointment.price)],
  ]
  if (appointment.notes) rows.push(['summary.notes', appointment.notes])

  const callButton = shop.phone && (
    <a className="bb-button" href={phoneHref(shop.phone)}>
      {t('button.call')} · {shop.phone}
    </a>
  )
  const bookNewLink = config.bookingUrl && (
    <a className="bb-button bb-button--ghost" href={config.bookingUrl}>
      {t('button.bookNew')}
    </a>
  )

  return (
    <section className="bb-step" aria-labelledby="bb-manage-title">
      {notice && (
        // tabIndex -1: not in the Tab order, but focusable from code (ManageFlow focuses it).
        <p className={`bb-notice bb-notice--${notice.kind}`} role="status" tabIndex={-1} ref={noticeRef}>
          {notice.text}
        </p>
      )}

      <h2 id="bb-manage-title" className="bb-title" tabIndex={-1} ref={headingRef}>
        {t('manage.greeting', { name: appointment.customerName })}
      </h2>

      {appointment.status === 'Cancelled' && <p className="bb-badge bb-badge--cancelled">{t('manage.status.cancelled')}</p>}
      {appointment.status !== 'Cancelled' && isPast && <p className="bb-badge">{t('manage.status.past')}</p>}

      <dl className={appointment.status === 'Cancelled' ? 'bb-review bb-review--cancelled' : 'bb-review'}>
        {rows.map(([label, value]) => (
          <div key={label} className="bb-review__row">
            <dt>{t(label)}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>

      {isBooked && !isPast && appointment.canChange && (
        <>
          <p className="bb-status">{t('manage.deadline', { deadline })}</p>
          {!service && <p className="bb-status">{t('manage.noOnline')}</p>}
          <div className="bb-actions">
            {service ? (
              <button type="button" className="bb-button" onClick={onChangeTime}>
                {t('button.changeTime')}
              </button>
            ) : (
              callButton
            )}
            <CancelBooking appointment={appointment} onNotice={onNotice} />
          </div>
        </>
      )}

      {/* Too late to change online: the deadline and the shop's phone instead of the buttons. */}
      {isBooked && !isPast && !appointment.canChange && (
        <>
          <p className="bb-status">{t('manage.tooLate', { deadline })}</p>
          <div className="bb-actions">{callButton}</div>
        </>
      )}

      {(appointment.status === 'Cancelled' || isPast) && <div className="bb-actions">{bookNewLink}</div>}
    </section>
  )
}

/**
 * "Cancel booking" + a confirmation dialog. The native <dialog> element opened with showModal() gives
 * a real modal for free: the rest of the page cannot be clicked or tabbed to, Esc closes it, and focus
 * returns to the button that opened it.
 */
function CancelBooking({ appointment, onNotice }: { appointment: AppointmentDetails; onNotice: (notice: Notice) => void }) {
  const { api, config } = useApp()
  const { t, pick, language } = useTexts()
  const queryClient = useQueryClient()
  const dialogRef = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const textId = useId()
  const token = config.manageToken ?? ''

  const cancel = useMutation({
    mutationFn: () => cancelAppointment(api, token),
    onSuccess: (updated) => {
      dialogRef.current?.close()
      // The response is the updated booking: put it straight into the cache instead of fetching again.
      queryClient.setQueryData(appointmentQuery(api, token).queryKey, updated)
      void queryClient.invalidateQueries({ queryKey: ['slots'] }) // a time became free
      onNotice({ kind: 'success', text: t('cancel.done') })
    },
    onError: (error) => {
      const text = staleBookingMessage(error)
      if (text) {
        // The booking changed under us (too late now, already cancelled, edited by the shop): show how
        // it stands now instead of an error inside the dialog.
        dialogRef.current?.close()
        void queryClient.invalidateQueries({ queryKey: appointmentQuery(api, token).queryKey })
        onNotice({ kind: 'error', text: t(text) })
      }
    },
  })

  function open() {
    cancel.reset()
    dialogRef.current?.showModal()
  }

  function confirm() {
    if (!cancel.isPending) cancel.mutate()
  }

  return (
    <>
      <button type="button" className="bb-button bb-button--ghost bb-button--danger" onClick={open}>
        {t('button.cancelBooking')}
      </button>

      <dialog ref={dialogRef} className="bb-dialog" aria-labelledby={titleId} aria-describedby={textId}>
        <h3 id={titleId} className="bb-dialog__title">
          {t('cancel.title')}
        </h3>
        <p id={textId}>
          {t('cancel.text', {
            service: pick(appointment.serviceName, appointment.serviceNameEn),
            when: formatWhen(language, appointment.startLocal),
          })}
        </p>

        {cancel.isError && !staleBookingMessage(cancel.error) && (
          <Alert>
            <p>{failureText(cancel.error)}</p>
          </Alert>
        )}

        {/* "Keep" comes first: showModal() focuses the first button, so Enter never cancels by accident. */}
        <div className="bb-actions">
          <button
            type="button"
            className="bb-button bb-button--ghost"
            disabled={cancel.isPending}
            onClick={() => dialogRef.current?.close()}
          >
            {t('button.keep')}
          </button>
          <button
            type="button"
            className="bb-button bb-button--danger"
            disabled={cancel.isPending}
            aria-busy={cancel.isPending}
            onClick={confirm}
          >
            {cancel.isPending ? t('button.cancelling') : t('button.cancelConfirm')}
          </button>
        </div>
      </dialog>
    </>
  )

  function failureText(error: Error): string {
    if (error instanceof NetworkError) return t('error.network')
    if (error instanceof ApiError && error.status === 429) return t('error.rateLimited')
    return t('error.generic')
  }
}

