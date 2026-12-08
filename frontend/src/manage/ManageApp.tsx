import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiError, NetworkError } from '../api/client'
import type { AppointmentDetails, PublicShop } from '../api/types'
import { appointmentQuery, shopQuery } from '../booking/queries'
import { useApp } from '../shared/appContext'
import { todayInTimeZone } from '../shared/dates'
import { phoneHref } from '../shared/format'
import { useTexts } from '../shared/i18n'
import { canGoBackWithinWidget, navigateSearch, useSearchParams } from '../shared/urlState'
import { ConfirmChange, PickTime } from './ChangeTime'
import { applyChange, backChange, findService, resolveChange, withoutChange, type ChangeChanges } from './manageState'
import { Overview, type Notice } from './Overview'

// The customer's manage page (/sq/rezervimi/{token}): shows the booking, lets them cancel it or move it
// to another time, until the shop's deadline. The same widget as the booking page, in "manage" mode.

export function ManageApp() {
  const { api, config } = useApp()
  const { t } = useTexts()
  const token = config.manageToken ?? ''

  // Two independent requests, started together: the shop (opening hours, services, phone) and the booking.
  const shop = useQuery(shopQuery(api, config.shopSlug))
  const appointment = useQuery(appointmentQuery(api, token))

  if (appointment.error instanceof ApiError && appointment.error.status === 404) {
    return <NotFound phone={shop.data?.phone ?? null} />
  }

  const error = shop.error ?? appointment.error
  if (error) {
    return (
      <div className="bb-status" role="alert">
        <p>{error instanceof NetworkError ? t('error.network') : t('error.generic')}</p>
        <button
          type="button"
          className="bb-button bb-button--ghost"
          onClick={() => {
            if (shop.isError) void shop.refetch()
            if (appointment.isError) void appointment.refetch()
          }}
        >
          {t('button.retry')}
        </button>
      </div>
    )
  }

  if (!shop.data || !appointment.data) {
    return (
      <p className="bb-status" role="status">
        {t('manage.loading')}
      </p>
    )
  }

  return <ManageFlow shop={shop.data} appointment={appointment.data} />
}

function ManageFlow({ shop, appointment }: { shop: PublicShop; appointment: AppointmentDetails }) {
  const params = useSearchParams()
  const today = todayInTimeZone(shop.timeZone)
  const service = findService(shop, appointment.serviceId)
  const change = resolveChange(params, shop, today, appointment, service)

  // A message after cancelling or moving the booking ("Time changed: ..."), shown above it.
  const [notice, setNotice] = useState<Notice | null>(null)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const noticeRef = useRef<HTMLParagraphElement>(null)

  // Focus follows the view, as in the booking flow: on a new view, the notice if there is one (so it is
  // read out first), else the heading. Not on the first render (page load).
  const isFirstRender = useRef(true)
  useEffect(() => {
    if (isFirstRender.current) {
      isFirstRender.current = false
      return
    }
    ;(noticeRef.current ?? headingRef.current)?.focus()
  }, [change.view])

  // A new notice in the same view (after cancelling, the overview stays the overview): focus it.
  useEffect(() => {
    if (notice) noticeRef.current?.focus()
  }, [notice])

  function go(changes: ChangeChanges, mode: 'push' | 'replace' = 'push') {
    navigateSearch(applyChange(params, changes), mode)
  }

  function goBack() {
    const changes = backChange[change.view]
    if (!changes) return
    if (canGoBackWithinWidget()) window.history.back()
    else go(changes, 'replace')
  }

  /** Back to the booking with a message, e.g. after the new time was saved. */
  function finish(message: Notice) {
    setNotice(message)
    navigateSearch(withoutChange(params), 'replace')
  }

  const section = { headingRef, onBack: goBack }

  switch (change.view) {
    case 'overview':
      return (
        <Overview
          shop={shop}
          appointment={appointment}
          service={service}
          notice={notice}
          noticeRef={noticeRef}
          headingRef={headingRef}
          onChangeTime={() => {
            setNotice(null)
            go({ change: '1' })
          }}
          onNotice={setNotice}
        />
      )

    case 'pickTime':
      return (
        service && (
          <PickTime
            {...section}
            shop={shop}
            today={today}
            appointment={appointment}
            service={service}
            selection={change}
            // Another stylist keeps the chosen day; another day replaces the URL; a time is a new step.
            onSelectStaff={(staff) => { go({ staff, date: change.date }, 'replace') }}
            onSelectDate={(date) => { go({ date }, 'replace') }}
            onSelectTime={(date, time) => { go({ date, time }) }}
          />
        )
      )

    case 'confirmChange':
      return (
        change.date &&
        change.time && (
          <ConfirmChange
            {...section}
            appointment={appointment}
            staffId={change.staffId}
            date={change.date}
            time={change.time}
            onDone={(text) => { finish({ kind: 'success', text }) }}
            onStale={(text) => { finish({ kind: 'error', text }) }}
            onPickTime={(time) => { go({ time }, 'replace') }}
            onChooseOtherTime={() => { go({ time: null }) }}
          />
        )
      )
  }
}

function NotFound({ phone }: { phone: string | null }) {
  const { config } = useApp()
  const { t } = useTexts()
  return (
    <section className="bb-step" aria-labelledby="bb-manage-title">
      <h2 id="bb-manage-title" className="bb-title">
        {t('manage.notFound.title')}
      </h2>
      <p className="bb-status">{t('manage.notFound.text')}</p>
      <div className="bb-actions">
        {phone && (
          <a className="bb-button" href={phoneHref(phone)}>
            {t('button.call')} · {phone}
          </a>
        )}
        {config.bookingUrl && (
          <a className="bb-button bb-button--ghost" href={config.bookingUrl}>
            {t('button.bookNew')}
          </a>
        )}
      </div>
    </section>
  )
}
