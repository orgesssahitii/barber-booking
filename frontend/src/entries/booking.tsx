import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createApiClient } from '../api/client'
import { BookingWidget } from '../booking/BookingWidget'
import type { AppServices } from '../shared/appContext'
import { readMountConfig } from '../shared/mountConfig'
import { createQueryClient } from '../shared/queryClient'
import '../booking/booking.css'

// Entry point for the booking island. The MVC page renders <div id="booking-root" data-...>, with a
// "call us" fallback inside for when JavaScript is off or fails; createRoot().render() replaces it.

const element = document.getElementById('booking-root')

if (element) {
  const config = readMountConfig(element)
  const services: AppServices = { config, api: createApiClient(config.apiBase) }

  element.classList.add('bb')
  createRoot(element).render(
    <StrictMode>
      <BookingWidget services={services} queryClient={createQueryClient()} />
    </StrictMode>,
  )
}
