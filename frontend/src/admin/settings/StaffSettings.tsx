import { useMutation } from '@tanstack/react-query'
import { useId, useRef, useState, type SubmitEvent } from 'react'
import { ApiError } from '../../api/client'
import type { InvitationLink, ServiceCatalog, SettingsStaff } from '../../api/settingsTypes'
import type { StaffRole } from '../../api/staffTypes'
import { formatWhen } from '../../shared/format'
import { useAdmin, useAdminTexts } from '../adminContext'
import { Drawer } from '../Drawer'
import { useToast } from '../toastContext'
import { fieldProps } from './fieldProps'
import {
  generalErrorKey, hasErrors, newShift, serverFieldErrors, STAFF_FIELDS, staffBody, staffForm, staffHasErrors, validateEmail,
  validateStaff, WEEK, type FieldError, type FormErrors, type StaffField, type StaffForm,
} from './settingsRules'
import { mergeErrors, useEditParam, useFocusFirstInvalid, useServiceCatalog, useSettingsSaved, useStaffList } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { FieldErrorText, QueryState } from './settingsUi'

const ROLES: StaffRole[] = ['Staff', 'Reception', 'Owner']

/** "2027-06-09T08:00:00Z" -> the shop's wall clock, for "valid until". */
function useShopTime() {
  const { setup, language } = useAdmin()
  return (utc: string) => {
    const parts = new Intl.DateTimeFormat('en-CA', {
      timeZone: setup.shop.timeZone, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
    }).formatToParts(new Date(utc))
    const part = (type: string) => parts.find((p) => p.type === type)?.value ?? ''
    return formatWhen(language, `${part('year')}-${part('month')}-${part('day')}T${part('hour')}:${part('minute')}`)
  }
}

/** Everyone who works (or worked) at the shop, and the drawer to add or change a person. */
export function StaffSettings() {
  const { s, pick } = useSettingsTexts()
  const { t } = useAdminTexts()
  const staff = useStaffList()
  const catalog = useServiceCatalog()
  const edit = useEditParam()
  const shopTime = useShopTime()
  const departments = new Map((catalog.data?.departments ?? []).map((d) => [d.id, d]))
  const editing = edit.editing === 'new' ? null : staff.data?.find((p) => p.id === edit.editing) ?? null

  return (
    <section aria-labelledby="staff-title" className="adm-settings__section">
      <div className="adm-settings__head">
        <div>
          <h2 id="staff-title">{s('staff.title')}</h2>
          <p className="adm-hint">{s('staff.intro')}</p>
        </div>
        <button type="button" className="adm-btn adm-btn--primary" onClick={() => { edit.open('new') }}>+ {s('staff.add')}</button>
      </div>

      <QueryState loading={staff.isPending || catalog.isPending} failed={staff.isError || catalog.isError}
        onRetry={() => { void staff.refetch(); void catalog.refetch() }}>
        <ul className="adm-list">
          {staff.data?.map((person) => (
            <li key={person.id} className={`adm-list__item${person.isActive ? '' : ' adm-list__item--off'}`}>
              <span className="adm-chip__dot adm-chip__dot--big" style={{ background: person.color }} aria-hidden="true" />
              <div className="adm-list__main">
                <strong>{person.displayName}{person.isCurrentUser && <span className="adm-muted"> · {s('staff.you')}</span>}</strong>
                <span className="adm-muted">
                  {t(`role.${person.role}`)}
                  {person.departmentIds.length > 0 && ' · '}
                  {person.departmentIds.map((id) => departments.get(id)).filter((d) => d !== undefined)
                    .map((d) => pick(d.name, d.nameEn)).join(', ')}
                </span>
                <span className="adm-chips">
                  {!person.isActive && <span className="adm-badge">{s('staff.inactive')}</span>}
                  <span className={`adm-badge adm-badge--login-${person.login.status}`}>
                    {s(`staff.login.${person.login.status}`, {
                      until: person.login.invitationExpiresUtc ? shopTime(person.login.invitationExpiresUtc) : '',
                    })}
                  </span>
                </span>
              </div>
              <button type="button" className="adm-btn adm-btn--small" onClick={() => { edit.open(person.id) }}
                aria-label={s('settings.edit', { name: person.displayName })}>{s('settings.editShort')}</button>
            </li>
          ))}
        </ul>
      </QueryState>

      {edit.editing !== null && staff.data && catalog.data && (edit.editing === 'new' || editing) && (
        <StaffDrawer key={String(edit.editing)} person={editing} catalog={catalog.data} onClose={edit.close} />
      )}
    </section>
  )
}

function StaffDrawer({ person, catalog, onClose }: { person: SettingsStaff | null; catalog: ServiceCatalog; onClose: () => void }) {
  const { s, pick } = useSettingsTexts()
  const { t } = useAdminTexts()
  const { api } = useAdmin()
  const toast = useToast()
  const saved = useSettingsSaved()
  const ids = useId()
  const [form, setForm] = useState<StaffForm>(() => staffForm(person))
  const [submitted, setSubmitted] = useState(false)
  const [serverErrors, setServerErrors] = useState<FormErrors<StaffField>>({})
  const [failure, setFailure] = useState<{ key: SettingsTextKey; count?: number } | null>(null)
  const { formRef, focusNextRender } = useFocusFirstInvalid()

  const serviceDepartment = new Map(catalog.services.map((x) => [x.id, x.departmentId]))
  const clientErrors = submitted ? validateStaff(form, serviceDepartment) : { fields: {}, shifts: {}, days: {} }
  const errors = mergeErrors(clientErrors.fields, serverErrors)
  const self = person?.isCurrentUser ?? false

  const change = (patch: Partial<StaffForm>) => {
    setForm((f) => ({ ...f, ...patch }))
    setServerErrors((e) => {
      const next = { ...e }
      for (const key of Object.keys(patch)) next[(key === 'shifts' ? 'workingHours' : key) as StaffField] = undefined
      return next
    })
    setFailure(null)
  }

  const save = useMutation({
    mutationFn: (body: ReturnType<typeof staffBody>) => (person ? api.updateStaff(person.id, body) : api.createStaff(body)),
    onSuccess: () => {
      saved()
      toast({ tone: 'success', message: s('settings.saved') })
      onClose()
    },
    onError: (error) => {
      const fields = serverFieldErrors(error, STAFF_FIELDS)
      if (fields) { setServerErrors(fields); focusNextRender(); return }
      if (error instanceof ApiError && error.code === 'staff.has_future_appointments') {
        setFailure({ key: 'staff.futureBookings', count: Number(error.problem.count) })
      } else setFailure({ key: generalErrorKey(error) })
    },
  })

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (save.isPending) return
    setSubmitted(true)
    if (staffHasErrors(validateStaff(form, serviceDepartment))) { focusNextRender(); return }
    save.mutate(staffBody(form))
  }

  const errorId = (field: StaffField) => `${ids}-${field}-error`
  const services = catalog.services.filter((x) => form.departmentIds.includes(x.departmentId))
  const roleChanging = person !== null && (form.role !== person.role || (person.isActive && !form.isActive))

  return (
    <Drawer title={person ? s('settings.edit', { name: person.displayName }) : s('staff.new')} closeLabel={t('button.close')} onClose={onClose} wide>
      <form ref={formRef} className="adm-form" onSubmit={submit} noValidate>
        <div className="adm-form__row">
          <label className="adm-field">
            <span>{s('staff.name')}</span>
            <input data-autofocus type="text" value={form.displayName} maxLength={100} autoComplete="off"
              {...fieldProps(errorId('displayName'), errors.displayName)} onChange={(e) => { change({ displayName: e.target.value }) }} />
            <FieldErrorText id={errorId('displayName')} error={errors.displayName} />
          </label>
          <label className="adm-field">
            <span>{s('staff.color')}</span>
            <input type="color" value={form.color} {...fieldProps(errorId('color'), errors.color)}
              onChange={(e) => { change({ color: e.target.value.toUpperCase() }) }} />
            <FieldErrorText id={errorId('color')} error={errors.color} />
          </label>
        </div>

        <label className="adm-field">
          <span>{s('staff.role')}</span>
          <select value={form.role} disabled={self} {...fieldProps(errorId('role'), errors.role)}
            aria-describedby={`${ids}-role-hint`} onChange={(e) => { change({ role: e.target.value as StaffRole }) }}>
            {ROLES.map((r) => <option key={r} value={r}>{t(`role.${r}`)}</option>)}
          </select>
          <span id={`${ids}-role-hint`} className="adm-hint">{self ? s('staff.selfRole') : s(`staff.roleHint.${form.role}`)}</span>
          <FieldErrorText id={errorId('role')} error={errors.role} />
        </label>

        <label className="adm-check">
          <input type="checkbox" checked={form.isActive} disabled={self} onChange={(e) => { change({ isActive: e.target.checked }) }} />
          {s('staff.isActive')}
        </label>
        <FieldErrorText id={errorId('isActive')} error={errors.isActive} />
        {roleChanging && <p className="adm-hint">{s('staff.roleChangeNote')}</p>}

        <fieldset className="adm-checks">
          <legend>{s('staff.departments')}</legend>
          {catalog.departments.map((d) => (
            <label key={d.id} className="adm-check">
              <input type="checkbox" checked={form.departmentIds.includes(d.id)} onChange={(e) => {
                const departmentIds = e.target.checked ? [...form.departmentIds, d.id] : form.departmentIds.filter((x) => x !== d.id)
                // Services of a department the person left go too.
                change({ departmentIds, serviceIds: form.serviceIds.filter((x) => departmentIds.includes(serviceDepartment.get(x) ?? -1)) })
              }} />
              {pick(d.name, d.nameEn)}
            </label>
          ))}
        </fieldset>

        <fieldset className="adm-checks adm-checks--columns" {...fieldProps(errorId('serviceIds'), errors.serviceIds)}>
          <legend>{s('staff.services')}</legend>
          {services.length === 0 && <p className="adm-hint">{s('staff.noServices')}</p>}
          {services.map((x) => (
            <label key={x.id} className={`adm-check${x.isActive ? '' : ' adm-muted'}`}>
              <input type="checkbox" checked={form.serviceIds.includes(x.id)} onChange={(e) => {
                change({ serviceIds: e.target.checked ? [...form.serviceIds, x.id] : form.serviceIds.filter((id) => id !== x.id) })
              }} />
              {pick(x.name, x.nameEn)}
            </label>
          ))}
          <FieldErrorText id={errorId('serviceIds')} error={errors.serviceIds} />
        </fieldset>

        <ShiftsEditor form={form} change={change} rowErrors={clientErrors.shifts} dayErrors={clientErrors.days}
          serverError={errors.workingHours} errorId={errorId('workingHours')} />

        <div className="adm-actions adm-actions--sticky">
          {(staffHasErrors(clientErrors) || hasErrors(serverErrors)) &&
            <p className="adm-field__error" role="alert">{s('settings.checkFields')}</p>}
          {failure && (
            <p className="adm-alert" role="alert" tabIndex={-1} ref={(el) => { el?.focus() }}>
              {s(failure.key, { count: failure.count ?? 0 })}
            </p>
          )}
          <button type="submit" className="adm-btn adm-btn--primary" disabled={save.isPending}>
            {save.isPending ? s('settings.saving') : s('settings.save')}
          </button>
        </div>
      </form>

      <InviteSection person={person} />
    </Drawer>
  )
}

/** The week, one row per day: several shifts on a day = a split shift (break in between). */
function ShiftsEditor({ form, change, rowErrors, dayErrors, serverError, errorId }: {
  form: StaffForm
  change: (patch: Partial<StaffForm>) => void
  rowErrors: Record<string, FieldError | undefined>
  dayErrors: Partial<Record<string, FieldError>>
  serverError: FieldError | undefined
  errorId: string
}) {
  const { s } = useSettingsTexts()
  const setShift = (key: string, patch: { start?: string; end?: string }) => {
    change({ shifts: form.shifts.map((x) => (x.key === key ? { ...x, ...patch } : x)) })
  }
  const monday = form.shifts.filter((x) => x.day === 'Monday')

  return (
    <fieldset className="adm-week" aria-describedby={serverError ? errorId : undefined}>
      <legend>{s('staff.hours')}</legend>
      <p className="adm-hint">{s('staff.hoursHint')}</p>
      {WEEK.map((day) => {
        const rows = form.shifts.filter((x) => x.day === day)
        const dayName = s(`day.${day}`)
        const dayError = dayErrors[day]
        return (
          <div key={day} className="adm-week__day">
            <span className="adm-week__name">{dayName}</span>
            <div className="adm-week__shifts">
              {rows.length === 0 && <span className="adm-muted">{s('staff.dayOff')}</span>}
              {rows.map((row) => {
                const error = rowErrors[row.key]
                const id = `${row.key}-error`
                return (
                  <div key={row.key} className="adm-week__shift">
                    <input type="time" step={300} value={row.start} aria-label={s('staff.shiftFrom', { day: dayName })}
                      {...fieldProps(id, error ?? dayError)} onChange={(e) => { setShift(row.key, { start: e.target.value }) }} />
                    <span aria-hidden="true">–</span>
                    <input type="time" step={300} value={row.end} aria-label={s('staff.shiftTo', { day: dayName })}
                      {...fieldProps(id, error ?? dayError)} onChange={(e) => { setShift(row.key, { end: e.target.value }) }} />
                    <button type="button" className="adm-icon-btn" aria-label={s('staff.removeShift', { from: row.start, to: row.end, day: dayName })}
                      onClick={() => { change({ shifts: form.shifts.filter((x) => x.key !== row.key) }) }}>×</button>
                    <FieldErrorText id={id} error={error ?? dayError} />
                  </div>
                )
              })}
              <button type="button" className="adm-btn adm-btn--small adm-btn--ghost" onClick={() => {
                const last = rows.at(-1)
                change({ shifts: [...form.shifts, last ? newShift(day, last.end, '20:00') : newShift(day)] })
              }}>+ {s('staff.addShift')}<span className="adm-visually-hidden"> ({dayName})</span></button>
            </div>
          </div>
        )
      })}
      {monday.length > 0 && (
        <button type="button" className="adm-btn adm-btn--small" onClick={() => {
          const weekdays = WEEK.slice(1, 5)
          change({
            shifts: [
              ...form.shifts.filter((x) => !weekdays.includes(x.day)),
              ...weekdays.flatMap((day) => monday.map((m) => newShift(day, m.start, m.end))),
            ],
          })
        }}>{s('staff.copyMonday')}</button>
      )}
      <FieldErrorText id={errorId} error={serverError} />
    </fieldset>
  )
}

/**
 * The login: a one-time link the owner sends the person. The link is shown once (the server keeps only a
 * hash of it), so it lives in this component's state and disappears when the drawer closes.
 */
function InviteSection({ person }: { person: SettingsStaff | null }) {
  const { s, language } = useSettingsTexts()
  const { api } = useAdmin()
  const toast = useToast()
  const saved = useSettingsSaved()
  const shopTime = useShopTime()
  const ids = useId()
  const [email, setEmail] = useState(person?.login.email ?? '')
  const [linkLanguage, setLinkLanguage] = useState<'sq' | 'en'>(language)
  const [emailError, setEmailError] = useState<FieldError | undefined>()
  const [link, setLink] = useState<InvitationLink | null>(null)
  const [failure, setFailure] = useState<SettingsTextKey | null>(null)
  const emailRef = useRef<HTMLInputElement>(null)

  const create = useMutation({
    mutationFn: () => api.createInvitation(person?.id ?? 0, email.trim(), linkLanguage),
    onSuccess: (result) => { setLink(result); saved() },
    onError: (error) => {
      if (error instanceof ApiError && error.code === 'staff.email_taken') setEmailError({ key: 'invite.emailTaken' })
      else if (serverFieldErrors(error, ['email'])) setEmailError({ key: 'error.email' })
      else { setFailure(generalErrorKey(error)); return }
      emailRef.current?.focus()
    },
  })
  const revoke = useMutation({
    mutationFn: () => api.revokeInvitation(person?.id ?? 0),
    onSuccess: () => { setLink(null); saved(); toast({ tone: 'success', message: s('invite.revoked') }) },
    onError: (error) => { setFailure(generalErrorKey(error)) },
  })

  const body = (() => {
    if (!person) return <p className="adm-hint">{s('invite.saveFirst')}</p>
    if (person.isCurrentUser) return <p className="adm-hint">{s('invite.self')}</p>
    if (!person.isActive) return <p className="adm-hint">{s('invite.inactive')}</p>
    const open = link?.expiresUtc ?? person.login.invitationExpiresUtc
    return (
      <form className="adm-form" noValidate onSubmit={(e) => {
        e.preventDefault()
        if (create.isPending) return
        const error = validateEmail(email)
        setEmailError(error)
        setFailure(null)
        if (error) emailRef.current?.focus()
        else create.mutate()
      }}>
        <p className="adm-hint">{s(person.login.status === 'Active' ? 'invite.explainReset' : 'invite.explain')}</p>
        <div className="adm-form__row">
          <label className="adm-field">
            <span>{s('invite.email')}</span>
            <input ref={emailRef} type="email" value={email} autoComplete="off" inputMode="email" spellCheck={false} maxLength={256}
              {...fieldProps(`${ids}-email-error`, emailError)}
              onChange={(e) => { setEmail(e.target.value); setEmailError(undefined) }} />
            <FieldErrorText id={`${ids}-email-error`} error={emailError} />
          </label>
          <label className="adm-field">
            <span>{s('invite.language')}</span>
            <select value={linkLanguage} onChange={(e) => { setLinkLanguage(e.target.value === 'en' ? 'en' : 'sq') }}>
              <option value="sq" lang="sq">Shqip</option>
              <option value="en" lang="en">English</option>
            </select>
          </label>
        </div>
        <div className="adm-actions">
          <button type="submit" className="adm-btn adm-btn--primary" disabled={create.isPending}>
            {s(open || person.login.status === 'Active' ? 'invite.createNew' : 'invite.create')}
          </button>
          {open && !link && <span className="adm-muted">{s('invite.open', { until: shopTime(open) })}</span>}
          {open && (
            <button type="button" className="adm-btn adm-btn--danger" disabled={revoke.isPending} onClick={() => { revoke.mutate() }}>
              {s('invite.revoke')}
            </button>
          )}
        </div>
        {link && <CopyLink link={link} until={shopTime(link.expiresUtc)} />}
        {failure && <p className="adm-alert" role="alert">{s(failure)}</p>}
      </form>
    )
  })()

  return (
    <section className="adm-invite" aria-labelledby={`${ids}-title`}>
      <h3 id={`${ids}-title`}>{s('invite.title')}</h3>
      {body}
    </section>
  )
}

function CopyLink({ link, until }: { link: InvitationLink; until: string }) {
  const { s } = useSettingsTexts()
  const ids = useId()
  const [copied, setCopied] = useState(false)
  return (
    <div className="adm-invite__link" role="status">
      <label className="adm-field">
        <span>{s('invite.link')}</span>
        {/* Focused when it appears: it scrolls into view, is read out, and is selected for copying by hand. */}
        <input id={`${ids}-link`} type="text" readOnly value={link.url} ref={(el) => { el?.focus(); el?.select() }}
          onFocus={(e) => { e.target.select() }} aria-describedby={`${ids}-until`} />
      </label>
      <div className="adm-actions">
        <button type="button" className="adm-btn" onClick={() => {
          void navigator.clipboard.writeText(link.url).then(() => { setCopied(true) }, () => { setCopied(false) })
        }}>{copied ? s('invite.copied') : s('invite.copy')}</button>
        <span id={`${ids}-until`} className="adm-hint">{s('invite.expires', { until })}</span>
      </div>
    </div>
  )
}
