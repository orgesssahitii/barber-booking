import { useId, useRef, useState, type ReactNode, type SubmitEvent } from 'react'
import { useTexts, type TextKey } from '../../shared/i18n'
import {
  hasErrors,
  limits,
  validateDetails,
  type CustomerDetails,
  type DetailsErrors,
  type DetailsField,
} from '../customerDetails'

interface DetailsStepProps {
  details: CustomerDetails
  /** Errors the server reported (400), shown at once next to their fields. */
  serverErrors: DetailsErrors
  onChange: (field: DetailsField, value: string) => void
  /** Called with the honeypot's value when the form is valid. */
  onSubmit: (website: string) => void
}

// A "controlled" form: the values live in the parent (BookingFlow) and every keystroke goes through
// onChange, so the summary step can show them and Back keeps what was typed.
// Validation runs on "Continue"; after the first attempt, errors update as you type.
export function DetailsStep({ details, serverErrors, onChange, onSubmit }: DetailsStepProps) {
  const { t } = useTexts()
  const [submitted, setSubmitted] = useState(false)
  const [errorSummary, setErrorSummary] = useState('')
  const inputs = useRef<Partial<Record<DetailsField, HTMLInputElement | HTMLTextAreaElement | null>>>({})
  const websiteRef = useRef<HTMLInputElement>(null)

  const clientErrors = submitted ? validateDetails(details) : {}
  const errors: DetailsErrors = { ...clientErrors, ...serverErrors }

  function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault() // stay on the page: we handle the form in JavaScript
    const found = validateDetails(details)
    setSubmitted(true)
    if (hasErrors(found)) {
      const count = Object.keys(found).length
      setErrorSummary(count === 1 ? t('details.errors.one') : t('details.errors.other', { count }))
      // Put the cursor in the first field to fix.
      const first = (['name', 'phone', 'email', 'notes'] as const).find((field) => field in found)
      if (first) inputs.current[first]?.focus()
      return
    }
    setErrorSummary('')
    onSubmit(websiteRef.current?.value ?? '')
  }

  const register = (field: DetailsField) => (element: HTMLInputElement | HTMLTextAreaElement | null) => {
    inputs.current[field] = element
  }

  return (
    // noValidate: no browser pop-ups; our messages appear next to the fields in the page's language.
    <form className="bb-form" noValidate onSubmit={handleSubmit}>
      <TextField label={t('details.name')} error={errors.name}>
        {(props) => (
          <input
            {...props}
            ref={register('name')}
            type="text"
            autoComplete="name"
            maxLength={limits.name}
            value={details.name}
            onChange={(e) => { onChange('name', e.target.value) }}
          />
        )}
      </TextField>

      <TextField label={t('details.phone')} hint={t('details.phone.hint')} error={errors.phone}>
        {(props) => (
          <input
            {...props}
            ref={register('phone')}
            type="tel"
            inputMode="tel"
            autoComplete="tel"
            placeholder="044 123 456"
            value={details.phone}
            onChange={(e) => { onChange('phone', e.target.value) }}
          />
        )}
      </TextField>

      <TextField label={t('details.email')} hint={t('details.email.hint')} error={errors.email}>
        {(props) => (
          <input
            {...props}
            ref={register('email')}
            type="email"
            inputMode="email"
            autoComplete="email"
            maxLength={limits.email}
            value={details.email}
            onChange={(e) => { onChange('email', e.target.value) }}
          />
        )}
      </TextField>

      <TextField label={t('details.notes')} hint={t('details.notes.hint')} error={errors.notes}>
        {(props) => (
          <textarea
            {...props}
            ref={register('notes')}
            rows={3}
            maxLength={limits.notes}
            value={details.notes}
            onChange={(e) => { onChange('notes', e.target.value) }}
          />
        )}
      </TextField>

      {/* Honeypot: invisible to people (moved off-screen, skipped by Tab and screen readers), but bots
          that fill in every field fill this one too; the server then ignores the booking. */}
      <div className="bb-honeypot" aria-hidden="true">
        <label htmlFor="bb-website">{t('details.honeypot')}</label>
        <input id="bb-website" name="website" type="text" tabIndex={-1} autoComplete="off" ref={websiteRef} />
      </div>

      {/* Screen readers announce this when it changes (aria-live), e.g. "Please correct 2 fields". */}
      <p className="bb-form__summary" aria-live="polite">
        {errorSummary}
      </p>

      <button type="submit" className="bb-button bb-button--block">
        {t('button.continue')}
      </button>
    </form>
  )
}

interface FieldProps {
  id: string
  className: string
  'aria-invalid': boolean
  'aria-describedby': string | undefined
}

interface TextFieldProps {
  label: string
  hint?: string
  error?: TextKey | undefined
  /** "Render prop": a function that receives the props the input needs (id, aria-*) and returns it. */
  children: (props: FieldProps) => ReactNode
}

/** Label + input + hint + error, wired together with ids so screen readers read them as one. */
function TextField({ label, hint, error, children }: TextFieldProps) {
  const { t } = useTexts()
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined
  const errorId = error ? `${id}-error` : undefined

  return (
    <div className={error ? 'bb-field bb-field--invalid' : 'bb-field'}>
      <label className="bb-field__label" htmlFor={id}>
        {label}
      </label>
      {children({
        id,
        className: 'bb-field__input',
        'aria-invalid': !!error,
        'aria-describedby': [errorId, hintId].filter(Boolean).join(' ') || undefined,
      })}
      {hint && (
        <p className="bb-field__hint" id={hintId}>
          {hint}
        </p>
      )}
      {error && (
        <p className="bb-field__error" id={errorId}>
          {t(error)}
        </p>
      )}
    </div>
  )
}
