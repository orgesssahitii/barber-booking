import { createContext, useContext } from 'react'
import type { ApiClient } from '../api/client'
import type { MountConfig } from './mountConfig'

// React "context" makes a value available to every component below the provider without passing it
// down as a prop through each level. Here: the mount config (shop, language) and the API client.

export interface AppServices {
  config: MountConfig
  api: ApiClient
}

export const AppContext = createContext<AppServices | null>(null)

export function useApp(): AppServices {
  const services = useContext(AppContext)
  if (!services) throw new Error('useApp() must be used inside <AppContext value={...}>.')
  return services
}
