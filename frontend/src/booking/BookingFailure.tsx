import type { IsoDate } from '../shared/dates'
import { formatLongDate } from '../shared/format'
import { useTexts } from '../shared/i18n'
import { Alert } from './Alert'
import type { Failure } from './bookingErrors'
import { SlotGroups } from './SlotGroups'

// The error box for a failed booking or time change (see bookingErrors.ts for how errors are sorted).

export interface FailureMessageProps {
  failure: Failure
  date: IsoDate
  onPickTime: (time: string) => void
  onRetry: () => void
  onChooseOtherTime: () => void
}

export function FailureMessage({ failure, date, onPickTime, onRetry, onChooseOtherTime }: FailureMessageProps) {
  const { t, language } = useTexts()

  switch (failure.kind) {
    case 'slotTaken': {
      const slots = failure.slots?.slots ?? []
      return (
        <Alert>
          <p>{slots.length > 0 ? t('error.slotTaken') : t('error.slotTaken.none')}</p>
          {slots.length > 0 && (
            <SlotGroups
              slots={slots}
              label={t('slots.label', { date: formatLongDate(language, date) })}
              onSelect={onPickTime}
            />
          )}
          <button type="button" className="bb-button bb-button--ghost" onClick={onChooseOtherTime}>
            {t('button.otherTime')}
          </button>
        </Alert>
      )
    }
    case 'time':
      return (
        <Alert>
          <p>{t('error.time')}</p>
          <button type="button" className="bb-button bb-button--ghost" onClick={onChooseOtherTime}>
            {t('button.otherTime')}
          </button>
        </Alert>
      )
    case 'rateLimited':
      return (
        <Alert>
          <p>{t('error.rateLimited')}</p>
        </Alert>
      )
    case 'network':
      return (
        <Alert>
          <p>{t('error.network')}</p>
          <button type="button" className="bb-button bb-button--ghost" onClick={onRetry}>
            {t('button.retry')}
          </button>
        </Alert>
      )
    case 'generic':
      return (
        <Alert>
          <p>{t('error.generic')}</p>
        </Alert>
      )
  }
}

