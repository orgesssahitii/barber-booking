import { QueryClientProvider, type QueryClient } from '@tanstack/react-query'
import { ManageApp } from '../manage/ManageApp'
import { AppContext, type AppServices } from '../shared/appContext'
import { BookingApp } from './BookingApp'

interface BookingWidgetProps {
  services: AppServices
  queryClient: QueryClient
}

/**
 * The whole booking island: the providers (query cache, config + API client) around the right app.
 * The entry file mounts it on the page; the component tests render exactly the same thing.
 */
export function BookingWidget({ services, queryClient }: BookingWidgetProps) {
  return (
    <QueryClientProvider client={queryClient}>
      <AppContext value={services}>
        {/* Same island, two pages: the booking page (data-mode="book") and the manage link ("manage"). */}
        {services.config.mode === 'manage' ? <ManageApp /> : <BookingApp />}
      </AppContext>
    </QueryClientProvider>
  )
}
