import type { ReactNode } from 'react'
import type { FieldError } from './settingsRules'
import { useSettingsTexts } from './settingsTexts'

/** The message under a field; its id is what the input's aria-describedby points at. */
export function FieldErrorText({ id, error }: { id: string; error: FieldError | undefined }) {
  const { s } = useSettingsTexts()
  if (!error) return null
  return <span id={id} className="adm-field__error">{s(error.key, error.params)}</span>
}

/** Loading / failed / ready for a settings list. */
export function QueryState({ loading, failed, onRetry, children }: {
  loading: boolean
  failed: boolean
  onRetry: () => void
  children: ReactNode
}) {
  const { s } = useSettingsTexts()
  if (failed) {
    return (
      <div className="adm-alert" role="alert">
        <p>{s('settings.loadFailed')}</p>
        <button type="button" className="adm-btn" onClick={onRetry}>{s('settings.retry')}</button>
      </div>
    )
  }
  if (loading) return <p className="adm-muted" role="status">{s('settings.loading')}</p>
  return <>{children}</>
}
