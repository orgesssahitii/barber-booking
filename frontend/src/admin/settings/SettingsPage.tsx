import { Link, Navigate, NavLink, useParams } from 'react-router'
import { AdminBrand } from '../AdminBrand'
import { useAdmin } from '../adminContext'
import { GallerySettings } from './GallerySettings'
import { ProfileSettingsForm } from './ProfileSettingsForm'
import { ServicesSettings } from './ServicesSettings'
import { useSettingsTexts } from './settingsTexts'
import { ShopSettingsForm } from './ShopSettingsForm'
import { StaffSettings } from './StaffSettings'

const TABS = ['services', 'staff', 'shop', 'profile', 'gallery'] as const
type Tab = (typeof TABS)[number]

/**
 * /admin/settings/:tab - the owner's settings. Other roles never get the link, and if they type the address
 * they see a short note: the real lock is on the server (every /api/staff/settings endpoint needs the Owner).
 */
export function SettingsPage() {
  const { s } = useSettingsTexts()
  const { me } = useAdmin()
  const { tab } = useParams()
  const current: Tab | null = TABS.find((t) => t === tab) ?? null
  if (!current) return <Navigate to="/settings/services" replace />

  return (
    <div className="adm adm-settings">
      <header className="adm-top">
        <AdminBrand />
        <span className="adm-top__spacer" />
        <Link className="adm-btn adm-btn--ghost" to="/">← {s('settings.back')}</Link>
      </header>
      <main className="adm-settings__main">
        <h1 className="adm-settings__title">{s('settings.title')}</h1>
        {me.role !== 'Owner' ? (
          <p className="adm-alert" role="alert">{s('settings.ownerOnly')}</p>
        ) : (
          <>
            <nav className="adm-segmented adm-segmented--links adm-settings__tabs" aria-label={s('settings.tabs')}>
              {TABS.map((t) => (
                <NavLink key={t} to={`/settings/${t}`} className="adm-segmented__link">{s(`settings.tab.${t}`)}</NavLink>
              ))}
            </nav>
            {current === 'services' && <ServicesSettings />}
            {current === 'staff' && <StaffSettings />}
            {current === 'shop' && <ShopSettingsForm />}
            {current === 'profile' && <ProfileSettingsForm />}
            {current === 'gallery' && <GallerySettings />}
          </>
        )}
      </main>
    </div>
  )
}
