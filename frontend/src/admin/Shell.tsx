import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, type SubmitEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate, useParams } from 'react-router'
import type { CalendarChangedEvent } from '../api/staffTypes'
import { formatLongDate, formatWhen } from '../shared/format'
import { addDays, isIsoDate, startOfWeek, type IsoDate } from '../shared/dates'
import { useAdmin, useAdminTexts } from './adminContext'
import { AppointmentPanel } from './AppointmentPanel'
import { bookableStaff, filterSearch, stepDate, useCalendarFilters, useCalendarLinks, useShopNow, type CalendarView } from './calendarState'
import { DayView } from './DayView'
import { useCalendarHub, type HubStatus } from './liveUpdates'
import { staffKeys } from './queries'
import { QuickAddDrawer } from './QuickAddDrawer'
import { useToast } from './toastContext'
import { WeekView } from './WeekView'

/** /admin/:view/:date - the frame around the calendar: top bar, filters, panels, live updates. */
export function Shell() {
  const params = useParams()
  const view: CalendarView | null = params.view === 'day' || params.view === 'week' ? params.view : null
  const date = isIsoDate(params.date) ? params.date : null
  if (!view || !date) return <GoToday />
  return <Calendar view={view} date={date} />
}

/** Anything unknown (and /admin itself) goes to today's day view, keeping the filters. */
export function GoToday() {
  const now = useShopNow()
  const { search } = useLocation()
  return <Navigate to={`/day/${now.date}${filterSearch(search)}`} replace />
}

function Calendar({ view, date }: { view: CalendarView; date: IsoDate }) {
  const { t, language } = useAdminTexts()
  const { config, connectHub } = useAdmin()
  const filters = useCalendarFilters()
  const links = useCalendarLinks()
  const navigate = useNavigate()
  const now = useShopNow()
  const status = useLiveCalendar(connectHub, config.hubUrl)
  const mainRef = useRef<HTMLElement>(null)

  const go = useCallback((target: IsoDate, targetView: CalendarView = view) => {
    void navigate(targetView === 'week' ? links.week(target) : links.day(target))
  }, [navigate, links, view])

  // Keyboard shortcuts, only when not typing and no panel is open.
  const panelOpen = filters.appointmentId !== null || filters.newBooking !== null
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (panelOpen || event.ctrlKey || event.metaKey || event.altKey || event.defaultPrevented) return
      const target = event.target as HTMLElement | null
      if (target?.closest('input, select, textarea, [contenteditable="true"]')) return
      const key = event.key.toLowerCase()
      if (key === 'n') { event.preventDefault(); filters.openNewBooking() }
      else if (key === 't') go(now.date)
      else if (key === 'arrowleft') go(stepDate(view, date, -1))
      else if (key === 'arrowright') go(stepDate(view, date, 1))
      else if (key === 'd') go(date, 'day')
      else if (key === 'w') go(date, 'week')
    }
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('keydown', onKey) }
  }, [panelOpen, filters, go, now.date, view, date])

  const title = view === 'week'
    ? `${formatLongDate(language, startOfWeek(date))} – ${formatLongDate(language, addDays(startOfWeek(date), 6))}`
    : formatLongDate(language, date)

  return (
    <div className="adm">
      <a className="adm-skip" href="#calendar">{t('skip')}</a>
      <TopBar status={status} />
      <nav className="adm-toolbar" aria-label={t('nav.label')}>
        <div className="adm-datenav">
          <button type="button" className="adm-icon-btn" aria-label={t(view === 'week' ? 'nav.previousWeek' : 'nav.previousDay')}
            onClick={() => { go(stepDate(view, date, -1)) }}>‹</button>
          <button type="button" className="adm-btn adm-btn--small" onClick={() => { go(now.date) }}
            aria-current={date === now.date ? 'date' : undefined}>{t('nav.today')}</button>
          <button type="button" className="adm-icon-btn" aria-label={t(view === 'week' ? 'nav.nextWeek' : 'nav.nextDay')}
            onClick={() => { go(stepDate(view, date, 1)) }}>›</button>
          <h1 className="adm-title">{title}</h1>
          <label className="adm-datepick">
            <span className="adm-visually-hidden">{t('nav.date')}</span>
            <input type="date" value={date} onChange={(e) => { if (isIsoDate(e.target.value)) go(e.target.value) }} />
          </label>
        </div>
        <div className="adm-segmented adm-segmented--links" role="group" aria-label={t('view.label')}>
          <Link to={links.day(date)} className="adm-segmented__link" aria-current={view === 'day' ? 'page' : undefined}>{t('view.day')}</Link>
          <Link to={links.week(date)} className="adm-segmented__link" aria-current={view === 'week' ? 'page' : undefined}>{t('view.week')}</Link>
        </div>
        <Filters />
      </nav>

      <main id="calendar" ref={mainRef} tabIndex={-1} className="adm-main">
        {view === 'day' ? <DayView date={date} /> : <WeekView date={date} />}
        <p className="adm-hint adm-shortcuts">{t('shortcuts.hint')}</p>
      </main>

      {filters.appointmentId !== null && (
        <AppointmentPanel key={filters.appointmentId} id={filters.appointmentId} onClose={filters.closePanel} />
      )}
      {filters.newBooking && (
        <QuickAddDrawer prefill={filters.newBooking} defaultDate={date} departmentId={filters.departmentId} onClose={filters.closePanel} />
      )}
    </div>
  )
}

function TopBar({ status }: { status: HubStatus }) {
  const { t } = useAdminTexts()
  const { setup, me, language, setLanguage, config, api } = useAdmin()
  const filters = useCalendarFilters()

  // Logout is a normal form POST to the MVC logout page (it clears the cookie and redirects). The form
  // needs an antiforgery token too: fetched just before sending.
  const logout = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = event.currentTarget
    const field = form.elements.namedItem('__RequestVerificationToken') as HTMLInputElement
    field.value = await api.antiforgeryToken()
    form.submit()
  }

  return (
    <header className="adm-top">
      <span className="adm-brand">{setup.shop.name}</span>
      <LiveBadge status={status} />
      <span className="adm-top__spacer" />
      <button type="button" className="adm-btn adm-btn--primary adm-btn--new" onClick={() => { filters.openNewBooking() }} aria-keyshortcuts="N">
        <span aria-hidden="true">+</span> <span className="adm-btn__label">{t('button.new')}</span>
      </button>
      <button type="button" className="adm-btn adm-btn--ghost" lang={language === 'sq' ? 'en' : 'sq'} aria-label={t('language.label')}
        onClick={() => { setLanguage(language === 'sq' ? 'en' : 'sq') }}>
        {t('language.switch')}
      </button>
      <details className="adm-menu">
        <summary className="adm-btn adm-btn--ghost" aria-label={t('user.menu')}>
          <span className="adm-avatar" aria-hidden="true">{me.displayName.slice(0, 1)}</span>
          <span className="adm-menu__name">{me.displayName}</span>
        </summary>
        <div className="adm-menu__panel">
          <p className="adm-muted">{me.displayName} · {t(`role.${me.role}`)}</p>
          {me.role === 'Owner' && <Link to="/settings/services">{t('user.settings')}</Link>}
          <a href={config.siteUrls[language]}>{t('user.website')}</a>
          <form method="post" action={config.logoutUrls[language]} onSubmit={(e) => { void logout(e) }}>
            <input type="hidden" name="__RequestVerificationToken" value="" />
            <button type="submit" className="adm-btn adm-btn--small">{t('user.logout')}</button>
          </form>
        </div>
      </details>
    </header>
  )
}

function LiveBadge({ status }: { status: HubStatus }) {
  const { t } = useAdminTexts()
  return (
    <span className={`adm-live adm-live--${status}`} role="status">
      <span className="adm-live__dot" aria-hidden="true" />
      <span className="adm-live__text">{t(`live.${status}`)}</span>
    </span>
  )
}

function Filters() {
  const { t, pick } = useAdminTexts()
  const { setup, me } = useAdmin()
  const filters = useCalendarFilters()
  const staff = bookableStaff(setup.staff)
    .filter((s) => filters.departmentId === null || s.departmentIds.includes(filters.departmentId))

  return (
    <div className="adm-filters">
      <div className="adm-segmented" role="group" aria-label={t('filter.department')}>
        <button type="button" className="adm-segmented__button" aria-pressed={filters.departmentId === null}
          onClick={() => { filters.setDepartment(null) }}>{t('filter.allDepartments')}</button>
        {setup.departments.map((d) => (
          <button key={d.id} type="button" className="adm-segmented__button" aria-pressed={filters.departmentId === d.id}
            onClick={() => { filters.setDepartment(d.id) }}>{pick(d.name, d.nameEn)}</button>
        ))}
      </div>
      <label className="adm-select">
        <span className="adm-visually-hidden">{t('filter.staff')}</span>
        <select value={filters.staffId ?? 'all'} onChange={(e) => {
          filters.setStaff(e.target.value === 'all' ? null : Number(e.target.value))
        }}>
          <option value="all">{t('filter.allStaff')}</option>
          {staff.map((s) => (
            <option key={s.id} value={s.id}>{s.id === me.staffId ? `${s.displayName} (${t('filter.mine')})` : s.displayName}</option>
          ))}
        </select>
      </label>
    </div>
  )
}

/**
 * Live updates: reload what changed, and announce new online bookings (the desk wants to know at once).
 * For the announcement we fetch the appointment through the API, so the toast shows only what this
 * user may see.
 */
function useLiveCalendar(connectHub: Parameters<typeof useCalendarHub>[0], hubUrl: string): HubStatus {
  const queryClient = useQueryClient()
  const { api, language } = useAdmin()
  const { t, pick } = useAdminTexts()
  const toast = useToast()
  const filters = useCalendarFilters()
  const openRef = useRef(filters.openAppointment)
  useEffect(() => { openRef.current = filters.openAppointment })

  const onEvent = (event: CalendarChangedEvent) => {
    void queryClient.invalidateQueries({ queryKey: staffKeys.appointments })
    if (event.appointmentId !== null) void queryClient.invalidateQueries({ queryKey: staffKeys.appointment(event.appointmentId) })
    if (event.kind === 'timeoff.changed') void queryClient.invalidateQueries({ queryKey: staffKeys.timeOff })
    // The owner changed services, staff or hours: reload the setup the calendar is drawn from.
    if (event.kind === 'setup.changed') void queryClient.invalidateQueries({ queryKey: staffKeys.all })
    if (event.kind === 'appointment.created' && event.source === 'Online' && event.appointmentId !== null) {
      const id = event.appointmentId
      api.appointment(id).then(
        (a) => {
          toast({
            tone: 'info',
            message: t('toast.online', {
              name: a.customerName, service: pick(a.serviceName, a.serviceNameEn), when: formatWhen(language, a.startLocal), staff: a.staffName,
            }),
            action: { label: t('toast.open'), onClick: () => { openRef.current(id) } },
          })
        },
        () => { toast({ tone: 'info', message: t('toast.onlineShort') }) },
      )
    }
  }

  return useCalendarHub(connectHub, hubUrl, {
    onEvent,
    onResync: () => { void queryClient.invalidateQueries({ queryKey: staffKeys.all }) },
  })
}
