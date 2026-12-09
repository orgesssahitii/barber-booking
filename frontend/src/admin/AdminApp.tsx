import { QueryClientProvider, useQuery, type QueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { BrowserRouter, MemoryRouter, Route, Routes } from 'react-router'
import type { Language } from '../shared/mountConfig'
import { AdminContext, AdminServicesContext, useAdminServices, type AdminServices, type AdminState } from './adminContext'
import { SettingsPage } from './settings/SettingsPage'
import { GoToday, Shell } from './Shell'
import { adminText } from './texts'
import { useToast } from './toastContext'
import { ToastProvider } from './Toasts'

/**
 * The dashboard island: providers + router. The entry uses the browser's address bar (BrowserRouter with
 * basename /admin); tests pass `initialPath` and get an in-memory router instead.
 */
export function AdminApp({ services, queryClient, initialPath }: {
  services: AdminServices
  queryClient: QueryClient
  initialPath?: string
}) {
  const routes = (
    <Routes>
      <Route path="/settings" element={<SettingsPage />} />
      <Route path="/settings/:tab" element={<SettingsPage />} />
      <Route path="/:view/:date" element={<Shell />} />
      <Route path="*" element={<GoToday />} />
    </Routes>
  )
  return (
    <QueryClientProvider client={queryClient}>
      <AdminServicesContext value={services}>
        <Loader>
          {initialPath === undefined
            ? <BrowserRouter basename={services.config.basePath}>{routes}</BrowserRouter>
            : <MemoryRouter initialEntries={[initialPath]}>{routes}</MemoryRouter>}
        </Loader>
      </AdminServicesContext>
    </QueryClientProvider>
  )
}

/** Loads who is logged in and the shop's setup once; shows a loading or error screen until then. */
function Loader({ children }: { children: ReactNode }) {
  const services = useAdminServices()
  const [language, setLanguageState] = useState<Language>(services.config.language)
  const me = useQuery({ queryKey: ['staff', 'me'], queryFn: () => services.api.me(), staleTime: Infinity })
  const setup = useQuery({ queryKey: ['staff', 'setup'], queryFn: () => services.api.setup(), staleTime: 5 * 60_000 })

  useEffect(() => { document.documentElement.lang = language }, [language])

  if (me.isError || setup.isError) {
    return (
      <div className="adm-boot" role="alert">
        <p>{adminText(language, 'app.error')}</p>
        <button type="button" className="adm-btn" onClick={() => { void me.refetch(); void setup.refetch() }}>
          {adminText(language, 'button.retry')}
        </button>
      </div>
    )
  }
  if (!me.data || !setup.data) return <div className="adm-boot" role="status">{adminText(language, 'app.loading')}</div>

  return (
    <ToastProvider closeLabel={adminText(language, 'button.close')}>
      <Ready services={services} me={me.data} setup={setup.data} language={language} setLanguageState={setLanguageState}>
        {children}
      </Ready>
    </ToastProvider>
  )
}

function Ready({ services, me, setup, language, setLanguageState, children }: Pick<AdminState, 'me' | 'setup' | 'language'> & {
  services: AdminServices
  setLanguageState: (language: Language) => void
  children: ReactNode
}) {
  const toast = useToast()

  // Switch at once, and remember it on the login (so the next visit, on any device, starts in it).
  const setLanguage = useCallback((next: Language) => {
    setLanguageState(next)
    services.api.setLanguage(next).catch(() => {
      toast({ tone: 'error', message: adminText(next, 'toast.languageFailed') })
    })
  }, [services.api, setLanguageState, toast])

  const state = useMemo<AdminState>(() => ({
    ...services,
    me,
    setup,
    language,
    setLanguage,
    staffById: new Map(setup.staff.map((s) => [s.id, s])),
    serviceById: new Map(setup.services.map((s) => [s.id, s])),
  }), [services, me, setup, language, setLanguage])

  return <AdminContext value={state}>{children}</AdminContext>
}
