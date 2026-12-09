import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState, type CSSProperties, type SubmitEvent } from 'react'
import type { AppointmentStatus, StaffAppointment } from '../api/staffTypes'
import { minutesOf } from './calendarLayout'
import { phoneHref, formatDuration, formatPrice, formatWhen } from '../shared/format'
import { wallClockTime } from '../shared/dates'
import { useAdmin, useAdminTexts } from './adminContext'
import { useShopNow } from './calendarState'
import { Drawer } from './Drawer'
import { staffKeys, storeAppointment, useAppointment } from './queries'
import { describeStaffError, failureKey, type StaffFailure } from './staffErrors'
import { StaffFailureAlert } from './StaffFailureAlert'

/** The details of one appointment, with its actions: done, no-show, cancel, back to booked, move. */
export function AppointmentPanel({ id, onClose }: { id: number; onClose: () => void }) {
  const { t } = useAdminTexts()
  const query = useAppointment(id)

  return (
    <Drawer title={t('details.title')} closeLabel={t('button.close')} onClose={onClose}>
      {query.isPending && <p className="adm-muted">{t('details.loading')}</p>}
      {query.isError && <p className="adm-alert" role="alert">{t('details.notFound')}</p>}
      {query.data && <AppointmentDetails appointment={query.data} />}
    </Drawer>
  )
}

function AppointmentDetails({ appointment }: { appointment: StaffAppointment }) {
  const { t, pick, count, language } = useAdminTexts()
  const { api, staffById, serviceById } = useAdmin()
  const queryClient = useQueryClient()
  const now = useShopNow()
  const [mode, setMode] = useState<'view' | 'move' | 'confirmCancel'>('view')
  const [notice, setNotice] = useState<string | null>(null)
  const [failure, setFailure] = useState<StaffFailure | null>(null)

  const started = appointment.startLocal.slice(0, 10) < now.date
    || (appointment.startLocal.slice(0, 10) === now.date && minutesOf(wallClockTime(appointment.startLocal)) <= now.minutes)

  const status = useMutation({
    mutationFn: (next: AppointmentStatus) => api.updateAppointment(appointment.id, { rowVersion: appointment.rowVersion, status: next }),
    onMutate: () => { setFailure(null); setNotice(null) },
    onSuccess: (saved) => {
      storeAppointment(queryClient, saved)
      setMode('view')
      setNotice(t('saved.status', { status: t(`status.${saved.status}`) }))
    },
    onError: (error) => {
      const described = describeStaffError(error, appointment.staffId)
      setFailure(described)
      if (described.kind === 'changed') void queryClient.invalidateQueries({ queryKey: staffKeys.appointment(appointment.id) })
    },
  })

  const service = serviceById.get(appointment.serviceId)
  const staff = staffById.get(appointment.staffId)
  const duration = minutesOf(wallClockTime(appointment.endLocal)) - minutesOf(wallClockTime(appointment.startLocal))

  return (
    <div className="adm-details">
      <section className="adm-details__customer" aria-label={t('details.customer')}>
        <p className="adm-details__name">{appointment.customerName}</p>
        {appointment.customerPhone
          ? <a className="adm-details__phone" href={phoneHref(appointment.customerPhone)}>{appointment.customerPhone}</a>
          : <span className="adm-muted">{t('details.noPhone')}</span>}
        {appointment.customerNoShowCount > 0 && (
          <span className="adm-badge adm-badge--warn">
            {count('details.noShows.one', 'details.noShows.other', appointment.customerNoShowCount)}
          </span>
        )}
      </section>

      <dl className="adm-facts">
        <dt>{t('details.when')}</dt>
        <dd>{formatWhen(language, appointment.startLocal)}–{wallClockTime(appointment.endLocal)} ({formatDuration(language, duration)})</dd>
        <dt>{t('details.service')}</dt>
        <dd>{pick(appointment.serviceName, appointment.serviceNameEn)}</dd>
        <dt>{t('details.staff')}</dt>
        <dd>
          <span className="adm-head__dot" style={{ '--staff-color': staff?.color ?? '#888' } as CSSProperties} /> {appointment.staffName}
        </dd>
        <dt>{t('details.price')}</dt>
        <dd>{formatPrice(language, appointment.price)}</dd>
        <dt>{t('details.source')}</dt>
        <dd>{t(`source.${appointment.source}`)}</dd>
        <dt>{t('details.status')}</dt>
        <dd><span className={`adm-badge adm-badge--${appointment.status.toLowerCase()}`}>{t(`status.${appointment.status}`)}</span></dd>
        {appointment.notes && (
          <>
            <dt>{t('details.notes')}</dt>
            <dd className="adm-details__notes">{appointment.notes}</dd>
          </>
        )}
      </dl>

      {notice && <p className="adm-notice" role="status">{notice}</p>}
      {failure && (
        <StaffFailureAlert key={failureKey(failure)} failure={failure} overrideLabel="problem.moveAnyway" pending={status.isPending}
          onOverride={() => undefined} onPickTime={() => undefined} />
      )}

      {!appointment.canEdit && <p className="adm-muted">{t('details.readOnly', { staff: appointment.staffName })}</p>}

      {appointment.canEdit && mode === 'view' && (
        <div className="adm-actions">
          {appointment.status === 'Booked' && (
            <>
              <button type="button" className="adm-btn adm-btn--primary" disabled={!started || status.isPending}
                onClick={() => { status.mutate('Completed') }}>{t('action.done')}</button>
              <button type="button" className="adm-btn" disabled={!started || status.isPending}
                onClick={() => { status.mutate('NoShow') }}>{t('action.noShow')}</button>
              <button type="button" className="adm-btn" onClick={() => { setFailure(null); setNotice(null); setMode('move') }}>
                {t('action.move')}
              </button>
              <button type="button" className="adm-btn adm-btn--danger" onClick={() => { setMode('confirmCancel') }}>
                {t('action.cancel')}
              </button>
              {!started && <p className="adm-hint">{t('action.notStartedHint')}</p>}
            </>
          )}
          {(appointment.status === 'Completed' || appointment.status === 'NoShow') && (
            <button type="button" className="adm-btn" disabled={status.isPending} onClick={() => { status.mutate('Booked') }}>
              {t('action.rebook')}
            </button>
          )}
        </div>
      )}

      {mode === 'confirmCancel' && (
        <div className="adm-confirm" role="group" aria-label={t('action.cancel')}>
          <p>{t('cancel.confirm')}</p>
          <div className="adm-actions">
            <button type="button" className="adm-btn" autoFocus onClick={() => { setMode('view') }}>{t('cancel.no')}</button>
            <button type="button" className="adm-btn adm-btn--danger" disabled={status.isPending}
              onClick={() => { status.mutate('Cancelled') }}>{t('cancel.yes')}</button>
          </div>
        </div>
      )}

      {mode === 'move' && service && (
        <MoveForm
          appointment={appointment}
          onDone={(saved) => {
            setMode('view')
            setNotice(t('saved.moved', { when: formatWhen(language, saved.startLocal), staff: saved.staffName }))
          }}
          onCancel={() => { setMode('view') }}
        />
      )}
    </div>
  )
}

/** Move to another time and/or staff member. Soft rules ask for confirmation; overlaps offer free times. */
function MoveForm({ appointment, onDone, onCancel }: {
  appointment: StaffAppointment
  onDone: (saved: StaffAppointment) => void
  onCancel: () => void
}) {
  const { t } = useAdminTexts()
  const { api, setup } = useAdmin()
  const queryClient = useQueryClient()
  const [staffId, setStaffId] = useState(appointment.staffId)
  const [date, setDate] = useState(appointment.startLocal.slice(0, 10))
  const [time, setTime] = useState(wallClockTime(appointment.startLocal))
  const [failure, setFailure] = useState<StaffFailure | null>(null)

  const candidates = setup.staff.filter((s) => s.serviceIds.includes(appointment.serviceId) || s.id === appointment.staffId)

  const move = useMutation({
    mutationFn: (overrideWarnings: boolean) => api.updateAppointment(appointment.id, {
      rowVersion: appointment.rowVersion, staffId, startLocal: `${date}T${time}`, overrideWarnings,
    }),
    onMutate: () => { setFailure(null) },
    onSuccess: (saved) => {
      storeAppointment(queryClient, saved)
      onDone(saved)
    },
    onError: (error) => {
      const described = describeStaffError(error, staffId)
      setFailure(described)
      // Someone else changed it: reload, so the next try sends the new rowVersion.
      if (described.kind === 'changed') void queryClient.invalidateQueries({ queryKey: staffKeys.appointment(appointment.id) })
    },
  })

  const fieldError = (name: string) => (failure?.kind === 'fields' ? failure.fields[name]?.[0] : undefined)

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!move.isPending) move.mutate(false)
  }

  return (
    <form className="adm-form adm-move" onSubmit={submit} noValidate>
      <h3>{t('move.title')}</h3>
      <label className="adm-field">
        <span>{t('quick.staff')}</span>
        <select value={staffId} onChange={(e) => { setStaffId(Number(e.target.value)); setFailure(null) }}
          aria-invalid={!!fieldError('staffId')}>
          {candidates.map((s) => <option key={s.id} value={s.id}>{s.displayName}</option>)}
        </select>
        {fieldError('staffId') && <span className="adm-field__error">{fieldError('staffId')}</span>}
      </label>
      <div className="adm-form__row">
        <label className="adm-field">
          <span>{t('quick.date')}</span>
          <input type="date" value={date} required onChange={(e) => { setDate(e.target.value); setFailure(null) }} />
        </label>
        <label className="adm-field">
          <span>{t('quick.time')}</span>
          <input type="time" step={300} value={time} required onChange={(e) => { setTime(e.target.value); setFailure(null) }}
            aria-invalid={!!fieldError('startLocal')} />
        </label>
      </div>
      {fieldError('startLocal') && <p className="adm-field__error">{fieldError('startLocal')}</p>}
      {failure && (
        <StaffFailureAlert key={failureKey(failure)} failure={failure} overrideLabel="problem.moveAnyway" pending={move.isPending}
          onOverride={() => { move.mutate(true) }}
          onPickTime={(picked) => { setTime(picked); setFailure(null) }} />
      )}
      <div className="adm-actions">
        <button type="submit" className="adm-btn adm-btn--primary" disabled={move.isPending}>
          {move.isPending ? t('move.saving') : t('move.submit')}
        </button>
        <button type="button" className="adm-btn" onClick={onCancel}>{t('button.cancel')}</button>
      </div>
    </form>
  )
}
