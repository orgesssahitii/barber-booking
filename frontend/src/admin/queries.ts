import { useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import type { StaffAppointment } from '../api/staffTypes'
import { useAdmin } from './adminContext'

// Query keys of the dashboard. Everything starts with 'staff', so one invalidation can reload it all
// (after a reconnect). A live event reloads appointments (all loaded ranges: only the visible ones
// refetch at once, the rest when shown again).

export const staffKeys = {
  all: ['staff'] as const,
  appointments: ['staff', 'appointments'] as const,
  range: (from: string, to: string) => ['staff', 'appointments', from, to] as const,
  appointment: (id: number) => ['staff', 'appointment', id] as const,
  timeOff: ['staff', 'timeOff'] as const,
  timeOffRange: (from: string, to: string) => ['staff', 'timeOff', from, to] as const,
  customers: (search: string) => ['staff', 'customers', search] as const,
}

export function useAppointments(from: string, to: string) {
  const { api } = useAdmin()
  return useQuery({
    queryKey: staffKeys.range(from, to),
    queryFn: ({ signal }) => api.appointments(from, to, signal),
    placeholderData: (previous) => previous, // keep the old day on screen while the next one loads
  })
}

export function useTimeOff(from: string, to: string) {
  const { api } = useAdmin()
  return useQuery({
    queryKey: staffKeys.timeOffRange(from, to),
    queryFn: ({ signal }) => api.timeOff(from, to, signal),
    placeholderData: (previous) => previous,
  })
}

export function useAppointment(id: number | null) {
  const { api } = useAdmin()
  return useQuery({
    queryKey: staffKeys.appointment(id ?? 0),
    queryFn: ({ signal }) => api.appointment(id ?? 0, signal),
    enabled: id !== null,
    retry: false,
  })
}

/** After a change: the panel shows the saved version at once, calendars reload. */
export function storeAppointment(queryClient: QueryClient, appointment: StaffAppointment) {
  queryClient.setQueryData(staffKeys.appointment(appointment.id), appointment)
  void queryClient.invalidateQueries({ queryKey: staffKeys.appointments })
}

export function useStoreAppointment() {
  const queryClient = useQueryClient()
  return (appointment: StaffAppointment) => { storeAppointment(queryClient, appointment) }
}
