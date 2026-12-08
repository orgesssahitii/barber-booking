import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { NetworkError } from '../api/client'
import type { AppointmentConfirmation, PublicShop } from '../api/types'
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
import { ConfirmationView } from './ConfirmationView'
import {
  emptyDetails,
  hasErrors,
  validateDetails,
  type CustomerDetails,
  type DetailsErrors,
  type DetailsField,
} from './customerDetails'
import { StepLayout } from './StepLayout'
import { DateTimeStep } from './steps/DateTimeStep'
import { DepartmentStep } from './steps/DepartmentStep'
import { DetailsStep } from './steps/DetailsStep'
import { ServiceStep } from './steps/ServiceStep'
import { StaffStep } from './steps/StaffStep'
import { SummaryStep } from './steps/SummaryStep'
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
  const urlStep = currentStep(selection)
  const headingRef = useRef<HTMLHeadingElement>(null)

  // What the customer types lives here, in React state: it survives moving between steps (this
  // component stays mounted) but never goes into the URL, where it would end up in history and logs.
  const [details, setDetails] = useState<CustomerDetails>(emptyDetails)
  const [serverErrors, setServerErrors] = useState<DetailsErrors>({})
  const [website, setWebsite] = useState('')
  const [confirmation, setConfirmation] = useState<AppointmentConfirmation | null>(null)

  // The summary needs valid details. After a refresh they are gone (not in the URL): show the form.
  const detailsReady = !hasErrors(validateDetails(details))
  const step = urlStep === 'summary' && !detailsReady ? 'details' : urlStep

  // Move keyboard focus to the new step's heading whenever the step changes, but not on the first
  // render (that would scroll the page to the widget and steal focus on page load).
  const isFirstRender = useRef(true)
  const view = confirmation ? 'confirmation' : step
  useEffect(() => {
    if (isFirstRender.current) {
      isFirstRender.current = false
      return
    }
    headingRef.current?.focus()
  }, [view])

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

  if (confirmation) {
    return (
      <ConfirmationView
        confirmation={confirmation}
        shop={shop}
        customerName={details.name.trim()}
        headingRef={headingRef}
        onBookAnother={() => {
          // Name and phone stay filled in for the next booking; the notes were for this one.
          setDetails((current) => ({ ...current, notes: '' }))
          setConfirmation(null)
        }}
      />
    )
  }

  /** The choices made before the current step, as a short line under the heading. */
  function summaryOf(s: Selection): string[] {
    const parts: string[] = []
    const early = step === 'service' || step === 'staff'
    if (step === 'summary') return parts // the summary lists everything itself
    if (early && s.department) parts.push(pick(s.department.name, s.department.nameEn))
    if (step === 'staff' && s.service) parts.push(pick(s.service.name, s.service.nameEn))
    if (!early && s.service) {
      parts.push(pick(s.service.name, s.service.nameEn))
      parts.push(formatDuration(language, s.service.durationMinutes))
      parts.push(formatPrice(language, s.service.price))
    }
    if (!early && s.staff) parts.push(s.staff === anyStaff ? t('staff.any') : s.staff.displayName)
    if (step === 'details' && s.date && s.time) parts.push(`${formatLongDate(language, s.date)} · ${s.time}`)
    return parts
  }

  const layout = {
    step,
    headingRef,
    summary: summaryOf(selection),
    ...(step === 'department' ? {} : { onBack: goBack }),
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
      return (
        <StepLayout {...layout} title={t('step.details.title')}>
          <DetailsStep
            details={details}
            serverErrors={serverErrors}
            onChange={(field, value) => {
              // "Updater" form of setState: builds the new object from the current one.
              setDetails((current) => ({ ...current, [field]: value }))
              // Typing in a field the server complained about clears that complaint.
              setServerErrors((current) => withoutField(current, field))
            }}
            onSubmit={(honeypot) => {
              setWebsite(honeypot)
              // After a refresh on the summary URL, review=1 is already there: the summary shows by itself
              // now that the details are valid.
              if (urlStep !== 'summary') choose({ review: '1' })
            }}
          />
        </StepLayout>
      )

    case 'summary':
      return (
        <StepLayout {...layout} title={t('step.summary.title')}>
          {selection.service && selection.staff && selection.date && selection.time && (
            <SummaryStep
              service={selection.service}
              staff={selection.staff}
              date={selection.date}
              time={selection.time}
              details={details}
              website={website}
              onBooked={(booked) => {
                setConfirmation(booked)
                // Clear the choices from the URL: a refresh now starts a new booking instead of
                // showing this summary again.
                choose({ department: null }, 'replace')
              }}
              onFixDetails={(errors) => {
                setServerErrors(errors)
                choose({ review: null }, 'replace')
              }}
              onPickTime={(time) => { choose({ time, review: '1' }, 'replace') }}
              onChooseOtherTime={() => { choose({ time: null }) }}
            />
          )}
        </StepLayout>
      )
  }
}

/** A copy of the errors without one field (state is never changed in place, always replaced). */
function withoutField(errors: DetailsErrors, field: DetailsField): DetailsErrors {
  return Object.fromEntries(Object.entries(errors).filter(([name]) => name !== field))
}
