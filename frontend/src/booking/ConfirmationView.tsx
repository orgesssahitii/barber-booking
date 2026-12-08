import type { Ref } from 'react'
import type { AppointmentConfirmation, PublicShop } from '../api/types'
import { useApp } from '../shared/appContext'
import { wallClockTime } from '../shared/dates'
import { formatLongDate, formatPrice } from '../shared/format'
import { buildIcs, downloadIcs } from '../shared/ics'
import { useTexts } from '../shared/i18n'
import { manageUrl } from '../shared/mountConfig'

interface ConfirmationViewProps {
  confirmation: AppointmentConfirmation
  shop: PublicShop
  customerName: string
  headingRef: Ref<HTMLHeadingElement>
  onBookAnother: () => void
}

export function ConfirmationView({ confirmation, shop, customerName, headingRef, onBookAnother }: ConfirmationViewProps) {
  const { config } = useApp()
  const { t, pick, language } = useTexts()

  // The server sends times as shop wall-clock time with offset: date = first 10 characters.
  const date = confirmation.startLocal.slice(0, 10)
  const time = wallClockTime(confirmation.startLocal)
  const serviceName = pick(confirmation.serviceName, confirmation.serviceNameEn)
  const link = manageUrl(config, confirmation.manageToken)
  const absoluteLink = link ? new URL(link, window.location.origin).href : null

  function addToCalendar() {
    const ics = buildIcs({
      uid: `appointment-${confirmation.appointmentId}@${shop.slug}`,
      title: `${serviceName} · ${shop.name}`,
      start: confirmation.startLocal,
      end: confirmation.endLocal,
      location: shop.address,
      description: [
        t('ics.staff', { name: confirmation.staffName }),
        absoluteLink ? t('ics.manage', { url: absoluteLink }) : null,
      ]
        .filter(Boolean)
        .join('\n'),
      url: absoluteLink,
    })
    downloadIcs(`${shop.slug}-${date}.ics`, ics)
  }

  return (
    <section className="bb-step bb-confirmation" aria-labelledby="bb-confirm-title">
      <div className="bb-confirmation__icon" aria-hidden="true">✓</div>
      <h2 id="bb-confirm-title" className="bb-title" tabIndex={-1} ref={headingRef}>
        {t('confirm.title')}
      </h2>
      <p className="bb-confirmation__lead">{t('confirm.lead', { name: customerName })}</p>

      <dl className="bb-review">
        <div className="bb-review__row">
          <dt>{t('summary.service')}</dt>
          <dd>{serviceName}</dd>
        </div>
        <div className="bb-review__row">
          <dt>{t('summary.staff')}</dt>
          <dd>{confirmation.staffName}</dd>
        </div>
        <div className="bb-review__row">
          <dt>{t('summary.when')}</dt>
          <dd>
            {formatLongDate(language, date)} · {time}
          </dd>
        </div>
        <div className="bb-review__row">
          <dt>{t('summary.price')}</dt>
          <dd>{formatPrice(language, confirmation.price)}</dd>
        </div>
        {shop.address && (
          <div className="bb-review__row">
            <dt>{t('confirm.address')}</dt>
            <dd>{shop.address}</dd>
          </div>
        )}
      </dl>

      <div className="bb-actions">
        <button type="button" className="bb-button" onClick={addToCalendar}>
          {t('button.addToCalendar')}
        </button>
        {link && (
          <a className="bb-button bb-button--ghost" href={link}>
            {t('button.manage')}
          </a>
        )}
      </div>
      {link && <p className="bb-status">{t('confirm.manageHint')}</p>}

      <button type="button" className="bb-link-button" onClick={onBookAnother}>
        {t('button.bookAnother')}
      </button>
    </section>
  )
}
