import { useAdminTexts } from './adminContext'
import type { StaffFailure } from './staffErrors'
import type { AdminTextKey } from './texts'

/** The alert for a failed booking or move. role="alert": read out at once. */
export function StaffFailureAlert({ failure, overrideLabel, onOverride, onPickTime, pending }: {
  failure: StaffFailure
  overrideLabel: AdminTextKey
  onOverride: () => void
  onPickTime: (time: string) => void
  pending: boolean
}) {
  const { t } = useAdminTexts()
  if (failure.kind === 'fields') return null // shown next to the fields

  return (
    // Focus moves to the alert (it may appear below the fold, under the sticky button): it scrolls into
    // view, is read out, and the next Tab reaches its button. The key remounts it for each new answer.
    <div className="adm-alert" role="alert" tabIndex={-1} ref={focusOnMount}>
      {failure.kind === 'needsConfirmation' && (
        <>
          <p>{t('problem.needsConfirmation')}</p>
          <ul>{failure.warnings.map((w) => <li key={w}>{t(`problem.warning.${w}`)}</li>)}</ul>
          <button type="button" className="adm-btn adm-btn--warn" onClick={onOverride} disabled={pending}>
            {t(overrideLabel)}
          </button>
        </>
      )}
      {failure.kind === 'slotTaken' && (
        <>
          <p>{failure.conflicts.length > 0
            ? failure.conflicts.map((c) => t(`problem.slotTaken.${c}`)).join(' ')
            : t('problem.slotTaken')}</p>
          {failure.freeTimes.length > 0 ? (
            <>
              <p>{t('problem.freeTimes')}</p>
              <div className="adm-chips">
                {failure.freeTimes.slice(0, 24).map((time) => (
                  <button key={time} type="button" className="adm-chip" onClick={() => { onPickTime(time) }}>{time}</button>
                ))}
              </div>
            </>
          ) : <p>{t('problem.noFreeTimes')}</p>}
        </>
      )}
      {failure.kind === 'changed' && <p>{t('problem.changed')}</p>}
      {failure.kind === 'message' && <p>{t(failure.key)}</p>}
    </div>
  )
}

/** Same function every render, so React calls it only when the element appears. */
function focusOnMount(element: HTMLElement | null) {
  element?.focus()
}
