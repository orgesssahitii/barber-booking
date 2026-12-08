import type { Service } from '../../api/types'
import { formatDuration, formatPrice } from '../../shared/format'
import { useTexts } from '../../shared/i18n'

interface ServiceStepProps {
  services: Service[]
  onSelect: (service: Service) => void
}

export function ServiceStep({ services, onSelect }: ServiceStepProps) {
  const { pick, language } = useTexts()

  return (
    <ul className="bb-options">
      {services.map((service) => {
        const description = language === 'en' ? (service.descriptionEn ?? service.description) : service.description
        return (
          <li key={service.id}>
            <button type="button" className="bb-option" onClick={() => { onSelect(service) }}>
              <span className="bb-option__main">
                <span className="bb-option__name">{pick(service.name, service.nameEn)}</span>
                {description && <span className="bb-option__description">{description}</span>}
              </span>
              <span className="bb-option__side">
                <span className="bb-option__price">{formatPrice(language, service.price)}</span>
                <span className="bb-option__meta">{formatDuration(language, service.durationMinutes)}</span>
              </span>
            </button>
          </li>
        )
      })}
    </ul>
  )
}
