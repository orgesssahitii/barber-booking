import { useMutation } from '@tanstack/react-query'
import { useId, useState, type ReactNode, type SubmitEvent } from 'react'
import type { ShopProfile } from '../../api/settingsTypes'
import { useAdmin } from '../adminContext'
import { useToast } from '../toastContext'
import { formatLocation, mapsPreviewUrl, parseMapLocation } from './mapLocation'
import { PROFILE_FIELDS, PROFILE_MAX, profileBody, profileForm, validateProfile, type ProfileField, type ProfileForm } from './profileRules'
import { generalErrorKey, hasErrors, serverFieldErrors, type FormErrors } from './settingsRules'
import { mergeErrors, useFocusFirstInvalid, useSettingsSaved, useShopProfile } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { ProfileImages } from './ProfileImages'
import { FieldErrorText, QueryState } from './settingsUi'

/** The shop's public face: name, contact, descriptions, social links, map pin. Owner only (the server checks). */
export function ProfileSettingsForm() {
  const profile = useShopProfile()
  return (
    <>
      <QueryState loading={profile.isPending} failed={profile.isError} onRetry={() => { void profile.refetch() }}>
        {/* Keyed by the saved version: after a save the form starts again from what the server stored. */}
        {profile.data && <ProfileFormView key={JSON.stringify(profile.data)} profile={profile.data} />}
      </QueryState>
      {/* Images save on their own (upload, then "Use this"), not with the form's Save button. */}
      <ProfileImages />
    </>
  )
}

function ProfileFormView({ profile }: { profile: ShopProfile }) {
  const { s } = useSettingsTexts()
  const { api } = useAdmin()
  const toast = useToast()
  const saved = useSettingsSaved()
  const ids = useId()
  const [form, setForm] = useState<ProfileForm>(() => profileForm(profile))
  const [submitted, setSubmitted] = useState(false)
  const [serverErrors, setServerErrors] = useState<FormErrors<ProfileField>>({})
  const [failure, setFailure] = useState<SettingsTextKey | null>(null)
  const { formRef, focusNextRender } = useFocusFirstInvalid()

  const client = submitted ? validateProfile(form) : {}
  const errors = mergeErrors(client, serverErrors)
  const location = parseMapLocation(form.mapLocation)

  const change = (patch: Partial<ProfileForm>) => { setForm((f) => ({ ...f, ...patch })); setServerErrors({}); setFailure(null) }

  const save = useMutation({
    mutationFn: () => api.updateShopProfile(profileBody(form)),
    onSuccess: () => { saved(); toast({ tone: 'success', message: s('settings.saved') }) },
    onError: (error) => {
      const fields = serverFieldErrors(error, PROFILE_FIELDS)
      if (fields) { setServerErrors(fields); focusNextRender() } else setFailure(generalErrorKey(error))
    },
  })

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (save.isPending) return
    setSubmitted(true)
    if (hasErrors(validateProfile(form))) { focusNextRender(); return }
    save.mutate()
  }

  /** A labelled input or textarea with optional hint and error, wired with aria-describedby. */
  const field = (name: ProfileField, label: SettingsTextKey, options: {
    hint?: SettingsTextKey; max: number; type?: string; multiline?: boolean; lang?: string; autoComplete?: string; extra?: ReactNode
  }) => {
    const error = errors[name]
    const hintId = options.hint ? `${ids}-${name}-hint` : undefined
    const errorId = `${ids}-${name}-error`
    const describedBy = [error ? errorId : null, hintId].filter(Boolean).join(' ') || undefined
    const common = {
      value: form[name],
      maxLength: options.max,
      lang: options.lang,
      'aria-invalid': error ? true as const : undefined,
      'aria-describedby': describedBy,
    }
    return (
      <label className="adm-field">
        <span>{s(label)}</span>
        {options.multiline ? (
          <textarea rows={3} {...common} onChange={(e) => { change({ [name]: e.target.value }) }} />
        ) : (
          <input type={options.type ?? 'text'} autoComplete={options.autoComplete ?? 'off'} {...common}
            onChange={(e) => { change({ [name]: e.target.value }) }} />
        )}
        {options.hint && <span id={hintId} className="adm-hint">{s(options.hint)}</span>}
        <FieldErrorText id={errorId} error={error} />
        {options.extra}
      </label>
    )
  }

  const mapStatus = location.status === 'found' ? (
    <p className="adm-profile__map" role="status">
      {s('profile.mapFound', { location: formatLocation(location.latitude, location.longitude) })}{' '}
      <a href={mapsPreviewUrl(location.latitude, location.longitude)} target="_blank" rel="noopener noreferrer">
        {s('profile.mapOpen')}
      </a>
    </p>
  ) : location.status === 'empty' ? <p className="adm-hint adm-profile__map" role="status">{s('profile.mapNone')}</p> : null

  return (
    <section aria-labelledby={`${ids}-title`} className="adm-settings__section">
      <h2 id={`${ids}-title`}>{s('profile.title')}</h2>
      <p className="adm-hint">{s('profile.intro')}</p>
      <form ref={formRef} className="adm-form adm-settings__form" onSubmit={submit} noValidate>
        <fieldset className="adm-profile__group">
          <legend>{s('profile.contact')}</legend>
          {field('name', 'profile.name', { max: PROFILE_MAX.name, autoComplete: 'organization' })}
          <div className="adm-form__row">
            {field('phone', 'profile.phone', { max: PROFILE_MAX.phone, type: 'tel', hint: 'profile.phoneHint' })}
            {field('email', 'profile.email', { max: PROFILE_MAX.email, type: 'email' })}
          </div>
          {field('address', 'profile.address', { max: PROFILE_MAX.address, hint: 'profile.addressHint' })}
        </fieldset>

        <fieldset className="adm-profile__group">
          <legend>{s('profile.about')}</legend>
          <p className="adm-hint">{s('profile.descriptionHint')}</p>
          {field('descriptionSq', 'profile.descriptionSq', { max: PROFILE_MAX.description, multiline: true, lang: 'sq' })}
          {field('descriptionEn', 'profile.descriptionEn', { max: PROFILE_MAX.description, multiline: true, lang: 'en' })}
        </fieldset>

        <fieldset className="adm-profile__group">
          <legend>{s('profile.social')}</legend>
          <p className="adm-hint">{s('profile.socialHint')}</p>
          {field('instagramUrl', 'profile.instagram', { max: PROFILE_MAX.url, type: 'url' })}
          {field('facebookUrl', 'profile.facebook', { max: PROFILE_MAX.url, type: 'url' })}
          {field('tikTokUrl', 'profile.tiktok', { max: PROFILE_MAX.url, type: 'url' })}
        </fieldset>

        <fieldset className="adm-profile__group">
          <legend>{s('profile.map')}</legend>
          {field('mapLocation', 'profile.mapLabel', { max: 2000, hint: 'profile.mapHint', extra: mapStatus })}
          {form.mapLocation.trim() !== '' && (
            <div>
              <button type="button" className="adm-btn" onClick={() => { change({ mapLocation: '' }) }}>
                {s('profile.mapClear')}
              </button>
            </div>
          )}
        </fieldset>

        <div className="adm-actions">
          <button type="submit" className="adm-btn adm-btn--primary" disabled={save.isPending}>
            {save.isPending ? s('settings.saving') : s('settings.save')}
          </button>
          {hasErrors(client) && <p className="adm-field__error" role="alert">{s('settings.checkFields')}</p>}
          {failure && <p className="adm-alert" role="alert" tabIndex={-1} ref={(el) => { el?.focus() }}>{s(failure)}</p>}
        </div>
      </form>
    </section>
  )
}
