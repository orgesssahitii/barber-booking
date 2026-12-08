import type { StaffMember } from '../../api/types'
import { useTexts } from '../../shared/i18n'
import { anyStaff } from '../bookingState'

interface StaffStepProps {
  staff: StaffMember[]
  onSelect: (choice: typeof anyStaff | StaffMember) => void
}

// "Anyone available" comes first: it shows the most free times, which is what most people want.
export function StaffStep({ staff, onSelect }: StaffStepProps) {
  const { t } = useTexts()

  return (
    <ul className="bb-options">
      <li>
        <button type="button" className="bb-option" onClick={() => { onSelect(anyStaff) }}>
          <span className="bb-avatar bb-avatar--any" aria-hidden="true">✦</span>
          <span className="bb-option__main">
            <span className="bb-option__name">{t('staff.any')}</span>
            <span className="bb-option__description">{t('staff.any.hint')}</span>
          </span>
        </button>
      </li>
      {staff.map((member) => (
        <li key={member.id}>
          <button type="button" className="bb-option" onClick={() => { onSelect(member) }}>
            {/* The staff colour from the dashboard calendar, as a small avatar with the initial. */}
            <span className="bb-avatar" style={{ backgroundColor: member.color }} aria-hidden="true">
              {member.displayName.charAt(0)}
            </span>
            <span className="bb-option__main">
              <span className="bb-option__name">{member.displayName}</span>
            </span>
          </button>
        </li>
      ))}
    </ul>
  )
}
