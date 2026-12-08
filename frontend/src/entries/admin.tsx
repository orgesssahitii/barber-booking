import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createApiClient } from '../api/client'
import { createStaffApi } from '../api/staffApi'
import { AdminApp } from '../admin/AdminApp'
import { readAdminConfig } from '../admin/adminConfig'
import type { AdminServices } from '../admin/adminContext'
import { createSignalRHub } from '../admin/liveUpdates'
import { createQueryClient } from '../shared/queryClient'
import '../admin/admin.css'

// Entry point of the staff dashboard island, mounted by the /admin MVC page into #admin-root.

const element = document.getElementById('admin-root')

if (element) {
  const config = readAdminConfig(element)
  // The login expired: go to the login page and come back to the same view afterwards.
  const goToLogin = () => {
    const back = window.location.pathname + window.location.search
    window.location.assign(`${config.loginUrl}?returnUrl=${encodeURIComponent(back)}`)
  }
  const services: AdminServices = {
    config,
    api: createStaffApi(createApiClient(config.apiBase), goToLogin),
    connectHub: createSignalRHub,
    now: () => new Date(),
  }

  element.className = 'adm-root'
  createRoot(element).render(
    <StrictMode>
      <AdminApp services={services} queryClient={createQueryClient()} />
    </StrictMode>,
  )
}
