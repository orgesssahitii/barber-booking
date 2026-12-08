import type { ReactNode, Ref } from 'react'
import { useTexts } from '../shared/i18n'
import { allSteps, type StepId } from './bookingState'

// The frame around every step: back button, "Step 2 of 6" + progress bar, the step's heading, the
// choices made so far, then the step itself.

interface StepLayoutProps {
  step: StepId
  title: string
  /** The h2 gets focus after each step change (BookingApp), so keyboard and screen-reader users land
   *  at the start of the new step instead of at the button they just pressed, which no longer exists. */
  headingRef: Ref<HTMLHeadingElement>
  /** Choices so far, shown under the heading ("Men · Haircut · 30 min · €8"). */
  summary?: string[]
  onBack?: () => void
  children: ReactNode
}

export function StepLayout({ step, title, headingRef, summary, onBack, children }: StepLayoutProps) {
  const { t } = useTexts()
  const number = allSteps.indexOf(step) + 1
  const total = allSteps.length

  return (
    <section className="bb-step" aria-labelledby="bb-step-title">
      <div className="bb-step__bar">
        {onBack ? (
          <button type="button" className="bb-back" onClick={onBack}>
            <span aria-hidden="true">←</span> {t('button.back')}
          </button>
        ) : (
          <span />
        )}
        <span className="bb-progress__text">{t('progress', { step: number, total })}</span>
      </div>

      {/* A real <progress> element: screen readers announce it as "progress bar, 33%". */}
      <progress className="bb-progress" max={total} value={number} aria-label={t('progress.label')} />

      <h2 id="bb-step-title" className="bb-title" tabIndex={-1} ref={headingRef}>
        {title}
      </h2>
      {summary && summary.length > 0 && (
        <p className="bb-summary">
          {summary.map((part, index) => (
            <span key={index}>{part}</span>
          ))}
        </p>
      )}

      {children}
    </section>
  )
}
