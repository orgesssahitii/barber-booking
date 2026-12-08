import { useEffect, useRef } from 'react'
import { useQuery } from '@tanstack/react-query'
import { NetworkError } from '../api/client'
import type { PublicShop } from '../api/types'
import { useApp } from '../shared/appContext'
import { todayInTimeZone } from '../shared/dates'
import { formatDuration, formatLongDate, formatPrice } from '../shared/format'
import { useTexts } from '../shared/i18n'
import { canGoBackWithinWidget, navigateSearch, useSearchParams } from '../shared/urlState'
import {
  anyStaff,
  applyChoices,
  backChanges,
  bookableDepartments,
  currentStep,
  resolveSelection,
  staffForService,
  type ChoiceChanges,
  type Selection,
} from './bookingState'
import { StepLayout } from './StepLayout'
import { DateTimeStep } from './steps/DateTimeStep'
import { DepartmentStep } from './steps/DepartmentStep'
import { ServiceStep } from './steps/ServiceStep'
import { StaffStep } from './steps/StaffStep'
import { shopQuery } from './queries'

// The booking widget. It loads the shop once, then shows one step at a time. Which step is decided
// by the URL alone (see bookingState.ts): the components never keep "current step" in React state,
// so refresh, the browser's Back button and the widget's own Back button all agree.

export function BookingApp() {
  const { api, config } = useApp()
  const { t } = useTexts()

  // useQuery fetches once, caches the result under the key, and re-renders this component when the
  // state changes (pending -> success / error).
  const shop = useQuery(shopQuery(api, config.shopSlug))

  if (shop.isPending) {
    return (
      <p className="bb-status" role="status">
        {t('loading.shop')}
      </p>
    )
  }

  if (shop.isError) {
    return (
      <div className="bb-status" role="alert">
        <p>{shop.error instanceof NetworkError ? t('error.network') : t('error.generic')}</p>
        <button type="button" className="bb-button bb-button--ghost" onClick={() => void shop.refetch()}>
          {t('button.retry')}
        </button>
      </div>
    )
  }

  return <BookingFlow shop={shop.data} />
}

function BookingFlow({ shop }: { shop: PublicShop }) {
  const { t, pick, language } = useTexts()
  const params = useSearchParams()
  const today = todayInTimeZone(shop.timeZone)
  const selection = resolveSelection(shop, params, today)
  const step = currentStep(selection)
  const headingRef = useRef<HTMLHeadingElement>(null)

  // Move keyboard focus to the new step's heading whenever the step changes, but not on the first
  // render (that would scroll the page to the widget and steal focus on page load).
  const isFirstRender = useRef(true)
  useEffect(() => {
    if (isFirstRender.current) {
      isFirstRender.current = false
      return
    }
    headingRef.current?.focus()
  }, [step])

  function choose(changes: ChoiceChanges, mode: 'push' | 'replace' = 'push') {
    navigateSearch(applyChoices(params, changes), mode)
  }

  function goBack() {
    const changes = backChanges[step]
    if (!changes) return
    // If we got here by a step inside the widget, behave exactly like the browser's Back button.
    // If the page was opened on this step (refresh, shared link), Back would leave the page:
    // replace the URL with the previous step instead.
    if (canGoBackWithinWidget()) window.history.back()
    else choose(changes, 'replace')
  }

  const layout = {
    step,
    headingRef,
    summary: summaryOf(selection),
    ...(step === 'department' ? {} : { onBack: goBack }),
  }

  /** The choices made before the current step, as a short line under the heading. */
  function summaryOf(s: Selection): string[] {
    const parts: string[] = []
    const early = step === 'service' || step === 'staff'
    if (early && s.department) parts.push(pick(s.department.name, s.department.nameEn))
    if (step === 'staff' && s.service) parts.push(pick(s.service.name, s.service.nameEn))
    if (!early && s.service) {
      parts.push(pick(s.service.name, s.service.nameEn))
      parts.push(formatDuration(language, s.service.durationMinutes))
      parts.push(formatPrice(language, s.service.price))
    }
    if (!early && s.staff) parts.push(s.staff === anyStaff ? t('staff.any') : s.staff.displayName)
    return parts
  }

  switch (step) {
    case 'department':
      return (
        <StepLayout {...layout} title={t('step.department.title')}>
          <DepartmentStep
            departments={bookableDepartments(shop)}
            onSelect={(department) => { choose({ department: String(department.id) }) }}
          />
        </StepLayout>
      )

    case 'service':
      return (
        <StepLayout {...layout} title={t('step.service.title')}>
          <ServiceStep
            services={selection.department?.services ?? []}
            onSelect={(service) => { choose({ service: String(service.id) }) }}
          />
        </StepLayout>
      )

    case 'staff':
      return (
        <StepLayout {...layout} title={t('step.staff.title')}>
          <StaffStep
            staff={selection.department && selection.service ? staffForService(selection.department, selection.service) : []}
            onSelect={(choice) => { choose({ staff: choice === anyStaff ? anyStaff : String(choice.id) }) }}
          />
        </StepLayout>
      )

    case 'datetime':
      return (
        <StepLayout {...layout} title={t('step.datetime.title')}>
          {selection.service && selection.staff && (
            <DateTimeStep
              shop={shop}
              today={today}
              serviceId={selection.service.id}
              staffId={selection.staff === anyStaff ? null : selection.staff.id}
              date={selection.date}
              // Another day replaces the URL (no history entry per tapped day); a time is a new step.
              onSelectDate={(date) => { choose({ date }, 'replace') }}
              onSelectTime={(date, time) => { choose({ date, time }) }}
            />
          )}
        </StepLayout>
      )

    case 'details':
      // Part 3 replaces this with the details form.
      return (
        <StepLayout {...layout} title={t('step.details.title')}>
          <p className="bb-chosen-time">
            {selection.date && formatLongDate(language, selection.date)} · {selection.time}
          </p>
          <p className="bb-status">{t('details.next')}</p>
        </StepLayout>
      )
  }
}
