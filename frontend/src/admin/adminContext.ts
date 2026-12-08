import { createContext, useContext } from 'react'
import type { StaffApi } from '../api/staffApi'
import type { CalendarService, CalendarSetup, CalendarStaff, StaffMe } from '../api/staffTypes'
import type { Language } from '../shared/mountConfig'
import type { AdminConfig } from './adminConfig'
import type { HubFactory } from './liveUpdates'
import { adminText, type AdminTextKey, type TextParams } from './texts'

/** Created once by the entry (or a test): config, API and the way to open a live connection. */
export interface AdminServices {
  config: AdminConfig
  api: StaffApi
  connectHub: HubFactory
  /** The current time; tests pass a fixed clock. */
  now: () => Date
}

/** Everything below the loading screen: services + who is logged in + the shop's calendar setup. */
export interface AdminState extends AdminServices {
  me: StaffMe
  setup: CalendarSetup
  language: Language
  setLanguage: (language: Language) => void
  staffById: Map<number, CalendarStaff>
  serviceById: Map<number, CalendarService>
}

export const AdminServicesContext = createContext<AdminServices | null>(null)
export const AdminContext = createContext<AdminState | null>(null)

export function useAdminServices(): AdminServices {
  const services = useContext(AdminServicesContext)
  if (!services) throw new Error('useAdminServices() must be used inside <AdminServicesContext>.')
  return services
}

export function useAdmin(): AdminState {
  const state = useContext(AdminContext)
  if (!state) throw new Error('useAdmin() must be used inside <AdminContext>.')
  return state
}

/** const { t, pick, language } = useAdminTexts() */
export function useAdminTexts() {
  const { language } = useAdmin()
  return {
    language,
    t: (key: AdminTextKey, params?: TextParams) => adminText(language, key, params),
    /** Database fields: English if present, else Albanian. */
    pick: (albanian: string, english: string | null | undefined) => (language === 'en' && english ? english : albanian),
    count: (one: AdminTextKey, other: AdminTextKey, count: number) =>
      adminText(language, count === 1 ? one : other, { count }),
  }
}
