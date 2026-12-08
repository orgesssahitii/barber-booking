import type { Department } from '../../api/types'
import { formatPrice } from '../../shared/format'
import { useTexts } from '../../shared/i18n'

interface DepartmentStepProps {
  departments: Department[]
  onSelect: (department: Department) => void
}

// A list of big tappable cards. Each card is a real <button>: it is focusable, works with Enter and
// Space, and screen readers announce it as a button, which a clickable <div> would not do.
export function DepartmentStep({ departments, onSelect }: DepartmentStepProps) {
  const { t, pick, language } = useTexts()

  return (
    <ul className="bb-options bb-options--cards">
      {departments.map((department) => {
        const count = department.services.length
        const cheapest = Math.min(...department.services.map((s) => s.price))
        return (
          <li key={department.id}>
            <button type="button" className="bb-option bb-option--card" onClick={() => { onSelect(department) }}>
              <span className="bb-option__name">{pick(department.name, department.nameEn)}</span>
              <span className="bb-option__meta">
                {count === 1 ? t('department.services.one') : t('department.services.other', { count })}
                {' · '}
                {t('department.from', { price: formatPrice(language, cheapest) })}
              </span>
              <span className="bb-option__chevron" aria-hidden="true">→</span>
            </button>
          </li>
        )
      })}
    </ul>
  )
}
