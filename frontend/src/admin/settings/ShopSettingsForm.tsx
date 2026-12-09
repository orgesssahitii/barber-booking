import { useMutation } from '@tanstack/react-query'
import { useId, useState, type SubmitEvent } from 'react'
import type { ShopSettings } from '../../api/settingsTypes'
import { useAdmin } from '../adminContext'
import { useToast } from '../toastContext'
import { fieldProps } from './fieldProps'
import {
  generalErrorKey, hasErrors, serverFieldErrors, SLOT_INTERVALS, shopBody, shopForm, validateShop,
  MAX_CUTOFF_HOURS, MAX_REMINDER_HOURS, type DayHours, type FormErrors, type ShopField, type ShopForm,
} from './settingsRules'
import { mergeErrors, useFocusFirstInvalid, useSettingsSaved, useShopSettings } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { FieldErrorText, QueryState } from './settingsUi'

const SHOP_FIELDS: ShopField[] = ['slotIntervalMinutes', 'cancellationCutoffHours', 'reminderHours', 'openingHours']

/** Opening hours of the week + the booking rules (slot interval, online cancelling cutoff, reminder email). */
export function ShopSettingsForm() {
  const settings = useShopSettings()
  return (
    <QueryState loading={settings.isPending} failed={settings.isError} onRetry={() => { void settings.refetch() }}>
      {/* Keyed by the saved version: after a save the form starts again from what the server stored. */}
      {settings.data && <ShopForm key={JSON.stringify(settings.data)} settings={settings.data} />}
    </QueryState>
  )
}

function ShopForm({ settings }: { settings: ShopSettings }) {
  const { s } = useSettingsTexts()
  const { api } = useAdmin()
  const toast = useToast()
  const saved = useSettingsSaved()
  const ids = useId()
  const [form, setForm] = useState<ShopForm>(() => shopForm(settings))
  const [submitted, setSubmitted] = useState(false)
  const [serverErrors, setServerErrors] = useState<FormErrors<ShopField>>({})
  const [failure, setFailure] = useState<SettingsTextKey | null>(null)
  const { formRef, focusNextRender } = useFocusFirstInvalid()

  const client = submitted ? validateShop(form) : { fields: {}, days: {} }
  const errors = mergeErrors(client.fields, serverErrors)

  const change = (patch: Partial<ShopForm>) => { setForm((f) => ({ ...f, ...patch })); setServerErrors({}); setFailure(null) }
  const changeDay = (day: DayHours['day'], patch: Partial<DayHours>) => {
    change({ days: form.days.map((d) => (d.day === day ? { ...d, ...patch } : d)) })
  }

  const save = useMutation({
    mutationFn: () => api.updateShopSettings(shopBody(form)),
    onSuccess: () => { saved(); toast({ tone: 'success', message: s('settings.saved') }) },
    onError: (error) => {
      const fields = serverFieldErrors(error, SHOP_FIELDS)
      if (fields) { setServerErrors(fields); focusNextRender() } else setFailure(generalErrorKey(error))
    },
  })

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (save.isPending) return
    setSubmitted(true)
    const result = validateShop(form)
    if (hasErrors(result.fields) || hasErrors(result.days)) { focusNextRender(); return }
    save.mutate()
  }

  const errorId = (field: string) => `${ids}-${field}-error`

  return (
    <section aria-labelledby={`${ids}-title`} className="adm-settings__section">
      <h2 id={`${ids}-title`}>{s('shop.title')}</h2>
      <form ref={formRef} className="adm-form adm-settings__form" onSubmit={submit} noValidate>
        <fieldset className="adm-week" aria-describedby={errors.openingHours ? errorId('openingHours') : `${ids}-hours-hint`}>
          <legend>{s('shop.hours')}</legend>
          <p id={`${ids}-hours-hint`} className="adm-hint">{s('shop.hoursHint')}</p>
          {form.days.map((d) => {
            const dayName = s(`day.${d.day}`)
            const error = client.days[d.day]
            return (
              <div key={d.day} className="adm-week__day">
                <label className="adm-check adm-week__name">
                  <input type="checkbox" checked={d.open} onChange={(e) => { changeDay(d.day, { open: e.target.checked }) }} />
                  {dayName}
                </label>
                <div className="adm-week__shifts">
                  {d.open ? (
                    <div className="adm-week__shift">
                      <input type="time" step={300} value={d.openTime} aria-label={s('shop.openFrom', { day: dayName })}
                        {...fieldProps(errorId(d.day), error)} onChange={(e) => { changeDay(d.day, { openTime: e.target.value }) }} />
                      <span aria-hidden="true">–</span>
                      <input type="time" step={300} value={d.closeTime} aria-label={s('shop.openTo', { day: dayName })}
                        {...fieldProps(errorId(d.day), error)} onChange={(e) => { changeDay(d.day, { closeTime: e.target.value }) }} />
                      <FieldErrorText id={errorId(d.day)} error={error} />
                    </div>
                  ) : <span className="adm-muted">{s('shop.closed')}</span>}
                </div>
              </div>
            )
          })}
          <FieldErrorText id={errorId('openingHours')} error={errors.openingHours} />
        </fieldset>

        <div className="adm-form__row">
          <label className="adm-field">
            <span>{s('shop.interval')}</span>
            <select value={form.slotIntervalMinutes} aria-describedby={`${ids}-interval-hint`}
              {...fieldProps(errorId('slotIntervalMinutes'), errors.slotIntervalMinutes)}
              onChange={(e) => { change({ slotIntervalMinutes: Number(e.target.value) }) }}>
              {SLOT_INTERVALS.map((m) => <option key={m} value={m}>{m} min</option>)}
            </select>
            <span id={`${ids}-interval-hint`} className="adm-hint">{s('shop.intervalHint')}</span>
            <FieldErrorText id={errorId('slotIntervalMinutes')} error={errors.slotIntervalMinutes} />
          </label>
          <label className="adm-field">
            <span>{s('shop.cutoff')}</span>
            <input type="number" inputMode="numeric" min={0} max={MAX_CUTOFF_HOURS} value={form.cancellationCutoffHours}
              aria-describedby={errors.cancellationCutoffHours ? errorId('cancellationCutoffHours') : `${ids}-cutoff-hint`}
              aria-invalid={errors.cancellationCutoffHours ? true : undefined}
              onChange={(e) => { change({ cancellationCutoffHours: e.target.value }) }} />
            <span id={`${ids}-cutoff-hint`} className="adm-hint">{s('shop.cutoffHint')}</span>
            <FieldErrorText id={errorId('cancellationCutoffHours')} error={errors.cancellationCutoffHours} />
          </label>
          <label className="adm-field">
            <span>{s('shop.reminder')}</span>
            <input type="number" inputMode="numeric" min={0} max={MAX_REMINDER_HOURS} value={form.reminderHours}
              aria-describedby={errors.reminderHours ? errorId('reminderHours') : `${ids}-reminder-hint`}
              aria-invalid={errors.reminderHours ? true : undefined}
              onChange={(e) => { change({ reminderHours: e.target.value }) }} />
            <span id={`${ids}-reminder-hint`} className="adm-hint">{s('shop.reminderHint')}</span>
            <FieldErrorText id={errorId('reminderHours')} error={errors.reminderHours} />
          </label>
        </div>
        <div className="adm-checks">
          {/* Personal: each owner decides for their own inbox (the email goes to their login address). */}
          <label className="adm-check">
            <input type="checkbox" checked={form.notifyMeOfOnlineBookings} aria-describedby={`${ids}-notify-hint`}
              onChange={(e) => { change({ notifyMeOfOnlineBookings: e.target.checked }) }} />
            {s('shop.notifyMe')}
          </label>
          <span id={`${ids}-notify-hint`} className="adm-hint">{s('shop.notifyMeHint')}</span>
        </div>
        <p className="adm-hint">{s('shop.existing')}</p>

        <div className="adm-actions">
          <button type="submit" className="adm-btn adm-btn--primary" disabled={save.isPending}>
            {save.isPending ? s('settings.saving') : s('settings.save')}
          </button>
          {(hasErrors(client.fields) || hasErrors(client.days)) && <p className="adm-field__error" role="alert">{s('settings.checkFields')}</p>}
          {failure && <p className="adm-alert" role="alert" tabIndex={-1} ref={(el) => { el?.focus() }}>{s(failure)}</p>}
        </div>
      </form>
    </section>
  )
}
