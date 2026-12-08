import { useEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { NetworkError } from '../../api/client'
import type { PublicShop } from '../../api/types'
import { useApp } from '../../shared/appContext'
import type { IsoDate } from '../../shared/dates'
import { formatDayParts, formatLongDate, phoneHref } from '../../shared/format'
import { useTexts } from '../../shared/i18n'
import { bookableDates, firstOpenDate, groupByDayPart, isOpenOn, nextOpenDate } from '../bookingState'
import { slotsQuery } from '../queries'

interface DateTimeStepProps {
  shop: PublicShop
  today: IsoDate
  serviceId: number
  /** null = anyone available */
  staffId: number | null
  /** The chosen date, or null: then the first open day is shown. */
  date: IsoDate | null
  onSelectDate: (date: IsoDate) => void
  onSelectTime: (date: IsoDate, time: string) => void
}

export function DateTimeStep({ date, ...props }: DateTimeStepProps) {
  const shownDate = date ?? firstOpenDate(props.shop, props.today)

  if (!shownDate) return <NoTimesSoon phone={props.shop.phone} />

  return (
    <>
      <DayStrip shop={props.shop} today={props.today} selected={shownDate} onSelect={props.onSelectDate} />
      {/* key={shownDate}: a new day gets a fresh SlotsPanel, so its local state (the "searching for
          the next free day" status) starts over instead of carrying over from the previous day. */}
      <SlotsPanel key={shownDate} {...props} date={shownDate} />
    </>
  )
}

// ---- Date strip --------------------------------------------------------------------------------

interface DayStripProps {
  shop: PublicShop
  today: IsoDate
  selected: IsoDate
  onSelect: (date: IsoDate) => void
}

function DayStrip({ shop, today, selected, onSelect }: DayStripProps) {
  const { t, language } = useTexts()
  const stripRef = useRef<HTMLDivElement>(null)

  // Keep the selected day visible: scroll the strip sideways so it sits in the middle.
  // useEffect runs after React has updated the page, when the buttons exist and can be measured.
  useEffect(() => {
    const strip = stripRef.current
    const button = strip?.querySelector<HTMLElement>('[aria-pressed="true"]')
    if (!strip || !button) return
    strip.scrollLeft = button.offsetLeft - strip.clientWidth / 2 + button.clientWidth / 2
  }, [selected])

  return (
    <div className="bb-days" role="group" aria-label={t('date.label')} ref={stripRef}>
      {bookableDates(today).map((date) => {
        const open = isOpenOn(shop, date)
        const parts = formatDayParts(language, date)
        const label = formatLongDate(language, date) + (open ? '' : `, ${t('date.closed')}`)
        return (
          <button
            key={date}
            type="button"
            className="bb-day"
            aria-pressed={date === selected}
            aria-label={label}
            disabled={!open}
            onClick={() => { onSelect(date) }}
          >
            <span className="bb-day__weekday">{date === today ? t('date.today') : parts.weekday}</span>
            <span className="bb-day__number">{parts.day}</span>
            <span className="bb-day__month">{open ? parts.month : t('date.closed')}</span>
          </button>
        )
      })}
    </div>
  )
}

// ---- Free times for one day ----------------------------------------------------------------------

type SlotsPanelProps = Omit<DateTimeStepProps, 'date'> & { date: IsoDate }

function SlotsPanel({ shop, today, serviceId, staffId, date, onSelectDate, onSelectTime }: SlotsPanelProps) {
  const { api, config } = useApp()
  const { t, language } = useTexts()
  const queryClient = useQueryClient()
  const [search, setSearch] = useState<'idle' | 'searching' | 'none' | 'failed'>('idle')

  const request = { serviceId, staffId, date }
  const slots = useQuery(slotsQuery(api, config.shopSlug, request))
  const nextDate = nextOpenDate(shop, today, date)

  // Prefetch: load the next open day's times in the background, so tapping it shows them instantly.
  // queryClient.query() fills the cache (or returns what is cached and fresh); useQuery for that day
  // later finds the data there. A failed prefetch does not matter: the day loads normally when tapped.
  useEffect(() => {
    if (nextDate) queryClient.query(slotsQuery(api, config.shopSlug, { serviceId, staffId, date: nextDate })).catch(ignore)
  }, [queryClient, api, config.shopSlug, serviceId, staffId, nextDate])

  // Empty day: walk forward through the open days (fetchQuery uses the cache where it can) and jump to
  // the first one with free times.
  async function goToNextFreeDay() {
    setSearch('searching')
    try {
      for (let candidate = nextDate; candidate; candidate = nextOpenDate(shop, today, candidate)) {
        const result = await queryClient.query(
          slotsQuery(api, config.shopSlug, { serviceId, staffId, date: candidate }),
        )
        if (result.slots.length > 0) {
          onSelectDate(candidate)
          return
        }
      }
      setSearch('none')
    } catch {
      setSearch('failed')
    }
  }

  const heading = t('slots.label', { date: formatLongDate(language, date) })

  if (slots.isPending) {
    return (
      <div className="bb-slots" aria-busy="true">
        <p className="bb-visually-hidden" role="status">{t('slots.loading')}</p>
        {[0, 1].map((group) => (
          <div key={group} className="bb-slot-group" aria-hidden="true">
            <span className="bb-skeleton bb-skeleton--label" />
            <div className="bb-times">
              {Array.from({ length: 6 }, (_, i) => <span key={i} className="bb-skeleton bb-skeleton--time" />)}
            </div>
          </div>
        ))}
      </div>
    )
  }

  if (slots.isError) {
    return (
      <div className="bb-slots bb-message" role="alert">
        <p>{slots.error instanceof NetworkError ? t('error.network') : t('error.generic')}</p>
        <button type="button" className="bb-button bb-button--ghost" onClick={() => void slots.refetch()}>
          {t('button.retry')}
        </button>
      </div>
    )
  }

  if (slots.data.slots.length === 0) {
    if (search === 'none' || !nextDate) return <NoTimesSoon phone={shop.phone} />
    return (
      <div className="bb-slots bb-message" role="status">
        <p>{search === 'failed' ? t('error.generic') : t('slots.empty')}</p>
        <button
          type="button"
          className="bb-button"
          disabled={search === 'searching'}
          onClick={() => void goToNextFreeDay()}
        >
          {search === 'searching' ? t('slots.searching') : t('slots.nextFreeDay')}
        </button>
      </div>
    )
  }

  return (
    <section className="bb-slots" aria-label={heading}>
      {groupByDayPart(slots.data.slots).map(({ part, times }) => (
        <div key={part} className="bb-slot-group" role="group" aria-labelledby={`bb-slots-${part}`}>
          <h3 id={`bb-slots-${part}`} className="bb-slot-group__title">{t(`slots.${part}`)}</h3>
          <div className="bb-times">
            {times.map((time) => (
              <button key={time} type="button" className="bb-time" onClick={() => { onSelectTime(date, time) }}>
                {time}
              </button>
            ))}
          </div>
        </div>
      ))}
    </section>
  )
}

function ignore() {}

function NoTimesSoon({ phone }: { phone: string | null }) {
  const { t } = useTexts()
  return (
    <div className="bb-slots bb-message" role="status">
      <p>{t('slots.noneSoon')}</p>
      {phone && (
        <a className="bb-button" href={phoneHref(phone)}>
          {t('button.call')} · {phone}
        </a>
      )}
    </div>
  )
}
