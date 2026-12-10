import { Link } from 'react-router'
import { useAdmin } from './adminContext'

/** Below this width the top bar shows only the icon (keep in step with admin.css). */
const PHONE_QUERY = '(max-width: 599px)'

/**
 * The shop's logo at the left of the dark top bar, linking to the calendar (/admin). The logo is drawn for dark
 * backgrounds only, which is why the top bar is the one dark part of the dashboard. On phones the icon replaces
 * the wordmark when there is one; without a logo the shop name shows as text.
 */
export function AdminBrand() {
  const { config, setup } = useAdmin()
  const { logo, logoMark } = config
  const name = setup.shop.name

  return (
    <Link to="/" className="adm-brand">
      {logo ? (
        <picture>
          {logoMark && <source media={PHONE_QUERY} srcSet={logoMark.url} width={logoMark.width} height={logoMark.height} />}
          <img className={logoMark ? 'adm-brand__logo adm-brand__logo--has-mark' : 'adm-brand__logo'}
            src={logo.url} width={logo.width} height={logo.height} alt={name} />
        </picture>
      ) : name}
    </Link>
  )
}
