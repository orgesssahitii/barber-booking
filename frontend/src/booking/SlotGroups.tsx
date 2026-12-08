import { useId } from 'react'
import type { Slot } from '../api/types'
import { useTexts } from '../shared/i18n'
import { groupByDayPart } from './bookingState'

interface SlotGroupsProps {
  slots: Slot[]
  /** Accessible name of the whole list, e.g. "Free times on Tuesday 8 June". */
  label: string
  onSelect: (time: string) => void
}

// Free times as buttons grouped Morning / Afternoon / Evening. Used by the date step and by the
// "someone just booked this time" message on the summary step.
export function SlotGroups({ slots, label, onSelect }: SlotGroupsProps) {
  const { t } = useTexts()
  // useId gives ids that are unique on the page, so two lists never share an id (aria-labelledby).
  const id = useId()

  return (
    <section className="bb-slots" aria-label={label}>
      {groupByDayPart(slots).map(({ part, times }) => (
        <div key={part} className="bb-slot-group" role="group" aria-labelledby={`${id}-${part}`}>
          <h3 id={`${id}-${part}`} className="bb-slot-group__title">
            {t(`slots.${part}`)}
          </h3>
          <div className="bb-times">
            {times.map((time) => (
              <button key={time} type="button" className="bb-time" onClick={() => { onSelect(time) }}>
                {time}
              </button>
            ))}
          </div>
        </div>
      ))}
    </section>
  )
}
