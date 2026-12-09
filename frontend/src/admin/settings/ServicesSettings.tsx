import { useMutation } from '@tanstack/react-query'
import { useId, useState, type SubmitEvent } from 'react'
import { ApiError } from '../../api/client'
import type { ServiceCatalog, SettingsService, SettingsStaff } from '../../api/settingsTypes'
import { formatPrice } from '../../shared/format'
import { useAdmin, useAdminTexts } from '../adminContext'
import { Drawer } from '../Drawer'
import { useToast } from '../toastContext'
import { fieldProps } from './fieldProps'
import {
  generalErrorKey, hasErrors, SERVICE_FIELDS, serverFieldErrors, serviceBody, serviceForm, validateService,
  type FormErrors, type ServiceField, type ServiceForm,
} from './settingsRules'
import { mergeErrors, useEditParam, useFocusFirstInvalid, useServiceCatalog, useSettingsSaved, useStaffList } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { FieldErrorText, QueryState } from './settingsUi'

/** The price list: every service per department (hidden ones too), and the drawer to add or change one. */
export function ServicesSettings() {
  const { s, pick, language } = useSettingsTexts()
  const catalog = useServiceCatalog()
  const staff = useStaffList()
  const edit = useEditParam()
  const staffById = new Map((staff.data ?? []).map((p) => [p.id, p]))

  const editing = edit.editing === 'new'
    ? null
    : catalog.data?.services.find((x) => x.id === edit.editing) ?? null

  return (
    <section aria-labelledby="services-title" className="adm-settings__section">
      <div className="adm-settings__head">
        <div>
          <h2 id="services-title">{s('services.title')}</h2>
          <p className="adm-hint">{s('services.intro')}</p>
        </div>
        <button type="button" className="adm-btn adm-btn--primary" onClick={() => { edit.open('new') }}>+ {s('services.add')}</button>
      </div>

      <QueryState loading={catalog.isPending || staff.isPending} failed={catalog.isError || staff.isError}
        onRetry={() => { void catalog.refetch(); void staff.refetch() }}>
        {catalog.data?.departments.map((department) => {
          const services = catalog.data.services.filter((x) => x.departmentId === department.id)
          return (
            <section key={department.id} className="adm-settings__group" aria-labelledby={`department-${String(department.id)}`}>
              <h3 id={`department-${String(department.id)}`}>{pick(department.name, department.nameEn)}</h3>
              {services.length === 0 ? <p className="adm-muted">{s('services.empty')}</p> : (
                <ul className="adm-list">
                  {services.map((service) => (
                    <li key={service.id} className={`adm-list__item${service.isActive ? '' : ' adm-list__item--off'}`}>
                      <div className="adm-list__main">
                        <strong>{pick(service.name, service.nameEn)}</strong>
                        <span className="adm-muted">
                          {s('services.minutes', { minutes: service.durationMinutes })}
                          {service.bufferAfterMinutes > 0 && ` ${s('services.buffer', { minutes: service.bufferAfterMinutes })}`}
                          {' · '}{formatPrice(language, service.price)}
                        </span>
                        <span className="adm-chips">
                          {service.staffIds.length === 0
                            ? <span className="adm-badge adm-badge--warn">{s('services.nobody')}</span>
                            : service.staffIds.map((id) => {
                              const person = staffById.get(id)
                              return person && (
                                <span key={id} className="adm-chip">
                                  <span className="adm-chip__dot" style={{ background: person.color }} aria-hidden="true" />
                                  {person.displayName}
                                </span>
                              )
                            })}
                          {!service.isActive && <span className="adm-badge">{s('services.hidden')}</span>}
                          {service.isActive && !service.showOnWebsite && <span className="adm-badge">{s('services.notOnWebsite')}</span>}
                        </span>
                      </div>
                      <button type="button" className="adm-btn adm-btn--small" onClick={() => { edit.open(service.id) }}
                        aria-label={s('settings.edit', { name: pick(service.name, service.nameEn) })}>
                        {s('settings.editShort')}
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          )
        })}
      </QueryState>

      {edit.editing !== null && catalog.data && staff.data && (edit.editing === 'new' || editing) && (
        <ServiceDrawer key={String(edit.editing)} service={editing} catalog={catalog.data} staff={staff.data} onClose={edit.close} />
      )}
    </section>
  )
}

function ServiceDrawer({ service, catalog, staff, onClose }: {
  service: SettingsService | null
  catalog: ServiceCatalog
  staff: SettingsStaff[]
  onClose: () => void
}) {
  const { s, pick } = useSettingsTexts()
  const { t } = useAdminTexts()
  const { api } = useAdmin()
  const toast = useToast()
  const saved = useSettingsSaved()
  const ids = useId()
  const [form, setForm] = useState<ServiceForm>(() => serviceForm(service, catalog.departments[0]?.id ?? null))
  const [submitted, setSubmitted] = useState(false)
  const [serverErrors, setServerErrors] = useState<FormErrors<ServiceField>>({})
  const [failure, setFailure] = useState<SettingsTextKey | null>(null)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const { formRef, focusNextRender } = useFocusFirstInvalid()

  const staffDepartments = new Map(staff.map((p) => [p.id, p.departmentIds]))
  const clientErrors = submitted ? validateService(form, staffDepartments) : {}
  const errors = mergeErrors(clientErrors, serverErrors)
  const departmentStaff = staff.filter((p) => p.isActive && form.departmentId !== null && p.departmentIds.includes(form.departmentId))

  const change = (patch: Partial<ServiceForm>) => {
    setForm((f) => ({ ...f, ...patch }))
    setServerErrors((e) => {
      const next = { ...e }
      for (const key of Object.keys(patch)) next[key as ServiceField] = undefined
      return next
    })
    setFailure(null)
  }

  const save = useMutation({
    mutationFn: (body: ReturnType<typeof serviceBody>) => (service ? api.updateService(service.id, body) : api.createService(body)),
    onSuccess: () => {
      saved()
      toast({ tone: 'success', message: s('settings.saved') })
      onClose()
    },
    onError: (error) => {
      const fields = serverFieldErrors(error, SERVICE_FIELDS)
      if (fields) { setServerErrors(fields); focusNextRender() } else setFailure(generalErrorKey(error))
    },
  })

  const remove = useMutation({
    mutationFn: () => api.deleteService(service?.id ?? 0),
    onSuccess: () => {
      saved()
      toast({ tone: 'success', message: s('services.deleted') })
      onClose()
    },
    onError: (error) => {
      setConfirmDelete(false)
      setFailure(error instanceof ApiError && error.code === 'service.in_use' ? 'services.inUse' : generalErrorKey(error))
    },
  })

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (save.isPending) return
    setSubmitted(true)
    if (hasErrors(validateService(form, staffDepartments))) { focusNextRender(); return }
    save.mutate(serviceBody(form))
  }

  const errorId = (field: ServiceField) => `${ids}-${field}-error`
  const title = service ? s('settings.edit', { name: pick(service.name, service.nameEn) }) : s('services.new')

  return (
    <Drawer title={title} closeLabel={t('button.close')} onClose={onClose} wide>
      <form ref={formRef} className="adm-form" onSubmit={submit} noValidate>
        <label className="adm-field">
          <span>{s('services.department')}</span>
          <select data-autofocus value={form.departmentId ?? ''} {...fieldProps(errorId('departmentId'), errors.departmentId)}
            onChange={(e) => {
              const departmentId = Number(e.target.value) || null
              // People of the old department cannot offer it any more.
              change({ departmentId, staffIds: form.staffIds.filter((id) => departmentId !== null && (staffDepartments.get(id) ?? []).includes(departmentId)) })
            }}>
            {catalog.departments.map((d) => <option key={d.id} value={d.id}>{pick(d.name, d.nameEn)}</option>)}
          </select>
          <FieldErrorText id={errorId('departmentId')} error={errors.departmentId} />
        </label>

        <div className="adm-form__row">
          <label className="adm-field">
            <span>{s('services.name')}</span>
            <input type="text" lang="sq" value={form.name} maxLength={150} {...fieldProps(errorId('name'), errors.name)}
              onChange={(e) => { change({ name: e.target.value }) }} />
            <FieldErrorText id={errorId('name')} error={errors.name} />
          </label>
          <label className="adm-field">
            <span>{s('services.nameEn')}</span>
            <input type="text" lang="en" value={form.nameEn} maxLength={100} {...fieldProps(errorId('nameEn'), errors.nameEn)}
              onChange={(e) => { change({ nameEn: e.target.value }) }} />
            <FieldErrorText id={errorId('nameEn')} error={errors.nameEn} />
          </label>
        </div>

        <div className="adm-form__row adm-form__row--3">
          <label className="adm-field">
            <span>{s('services.duration')}</span>
            <input type="number" inputMode="numeric" min={5} max={480} step={5} value={form.durationMinutes}
              {...fieldProps(errorId('durationMinutes'), errors.durationMinutes)}
              onChange={(e) => { change({ durationMinutes: e.target.value }) }} />
            <FieldErrorText id={errorId('durationMinutes')} error={errors.durationMinutes} />
          </label>
          <label className="adm-field">
            <span>{s('services.bufferField')}</span>
            <input type="number" inputMode="numeric" min={0} max={120} step={5} value={form.bufferAfterMinutes}
              {...fieldProps(errorId('bufferAfterMinutes'), errors.bufferAfterMinutes)}
              aria-describedby={errors.bufferAfterMinutes ? errorId('bufferAfterMinutes') : `${ids}-buffer-hint`}
              onChange={(e) => { change({ bufferAfterMinutes: e.target.value }) }} />
            <FieldErrorText id={errorId('bufferAfterMinutes')} error={errors.bufferAfterMinutes} />
          </label>
          <label className="adm-field">
            <span>{s('services.price')}</span>
            <input type="text" inputMode="decimal" value={form.price} autoComplete="off" {...fieldProps(errorId('price'), errors.price)}
              onChange={(e) => { change({ price: e.target.value }) }} />
            <FieldErrorText id={errorId('price')} error={errors.price} />
          </label>
        </div>
        <p id={`${ids}-buffer-hint`} className="adm-hint">{s('services.bufferHint')}</p>
        {service && <p className="adm-hint">{s('services.priceChange')}</p>}

        <fieldset className="adm-checks" {...fieldProps(errorId('staffIds'), errors.staffIds)}>
          <legend>{s('services.staff')}</legend>
          <p className="adm-hint">{s('services.staffHint')}</p>
          {departmentStaff.map((p) => (
            <label key={p.id} className="adm-check">
              <input type="checkbox" checked={form.staffIds.includes(p.id)} onChange={(e) => {
                change({ staffIds: e.target.checked ? [...form.staffIds, p.id] : form.staffIds.filter((id) => id !== p.id) })
              }} />
              <span className="adm-chip__dot" style={{ background: p.color }} aria-hidden="true" />
              {p.displayName}
            </label>
          ))}
          <FieldErrorText id={errorId('staffIds')} error={errors.staffIds} />
        </fieldset>

        <label className="adm-field">
          <span>{s('services.description')}</span>
          <textarea rows={2} lang="sq" maxLength={1000} value={form.description} {...fieldProps(errorId('description'), errors.description)}
            onChange={(e) => { change({ description: e.target.value }) }} />
          <FieldErrorText id={errorId('description')} error={errors.description} />
        </label>
        <label className="adm-field">
          <span>{s('services.descriptionEn')}</span>
          <textarea rows={2} lang="en" maxLength={500} value={form.descriptionEn} {...fieldProps(errorId('descriptionEn'), errors.descriptionEn)}
            onChange={(e) => { change({ descriptionEn: e.target.value }) }} />
          <FieldErrorText id={errorId('descriptionEn')} error={errors.descriptionEn} />
        </label>

        <div className="adm-checks">
          <label className="adm-check">
            <input type="checkbox" checked={form.isActive} onChange={(e) => { change({ isActive: e.target.checked }) }} />
            {s('services.isActive')}
          </label>
          <label className="adm-check">
            <input type="checkbox" checked={form.showOnWebsite} onChange={(e) => { change({ showOnWebsite: e.target.checked }) }} />
            {s('services.showOnWebsite')}
          </label>
        </div>

        {service && !service.hasAppointments && (
          <div className="adm-actions">
            {confirmDelete ? (
              <div className="adm-confirm" role="group" aria-label={s('services.delete')}>
                <p>{s('services.deleteConfirm', { name: service.name })}</p>
                <button type="button" className="adm-btn" onClick={() => { setConfirmDelete(false) }}>{t('button.cancel')}</button>
                <button type="button" className="adm-btn adm-btn--danger" disabled={remove.isPending} onClick={() => { remove.mutate() }}>
                  {s('services.deleteYes')}
                </button>
              </div>
            ) : (
              <button type="button" className="adm-btn adm-btn--danger" onClick={() => { setConfirmDelete(true) }}>{s('services.delete')}</button>
            )}
          </div>
        )}

        <div className="adm-actions adm-actions--sticky">
          {hasErrors(errors) && <p className="adm-field__error" role="alert">{s('settings.checkFields')}</p>}
          {failure && <p className="adm-alert" role="alert" tabIndex={-1} ref={(el) => { el?.focus() }}>{s(failure)}</p>}
          <button type="submit" className="adm-btn adm-btn--primary" disabled={save.isPending}>
            {save.isPending ? s('settings.saving') : s('settings.save')}
          </button>
        </div>
      </form>
    </Drawer>
  )
}
