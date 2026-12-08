import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createApiClient } from '../api/client'
import { BookingApp } from '../booking/BookingApp'
import { AppContext, type AppServices } from '../shared/appContext'
import { readMountConfig } from '../shared/mountConfig'
import '../booking/booking.css'

// Entry point for the booking island. The MVC page renders <div id="booking-root" data-...>, with a
// "call us" fallback inside for when JavaScript is off or fails; createRoot().render() replaces it.

const element = document.getElementById('booking-root')

if (element) {
  const config = readMountConfig(element)
  const services: AppServices = { config, api: createApiClient(config.apiBase) }

  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000, // reuse fetched data for 30 s before refetching in the background
        retry: 1,
        refetchOnWindowFocus: false, // a booking form should not jump around when you switch tabs
      },
    },
  })

  element.classList.add('bb')
  createRoot(element).render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <AppContext value={services}>
          <BookingApp />
        </AppContext>
      </QueryClientProvider>
    </StrictMode>,
  )
}
