import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef } from 'react'
import { useLocation, useNavigate, useSearchParams } from 'react-router'
import { useAdmin } from '../adminContext'
import type { FieldError, FormErrors } from './settingsRules'

// Query keys start with 'staff' like the calendar's, so a reconnect (invalidate 'staff') reloads them too.
export const settingsKeys = {
  all: ['staff', 'settings'] as const,
  shop: ['staff', 'settings', 'shop'] as const,
  profile: ['staff', 'settings', 'profile'] as const,
  images: ['staff', 'settings', 'images'] as const,
  gallery: ['staff', 'settings', 'gallery'] as const,
  services: ['staff', 'settings', 'services'] as const,
  staff: ['staff', 'settings', 'staff'] as const,
}

export function useServiceCatalog() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.services, queryFn: () => api.serviceCatalog() })
}

export function useStaffList() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.staff, queryFn: () => api.staffList() })
}

export function useShopSettings() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.shop, queryFn: () => api.shopSettings() })
}

export function useShopProfile() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.profile, queryFn: () => api.shopProfile() })
}

export function useGallery() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.gallery, queryFn: () => api.gallery() })
}

export function useShopImages() {
  const { api } = useAdmin()
  return useQuery({ queryKey: settingsKeys.images, queryFn: () => api.shopImages() })
}

/** After a save: every settings list and the calendar's setup (staff, services, hours) reload. */
export function useSettingsSaved() {
  const queryClient = useQueryClient()
  return useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: settingsKeys.all })
    void queryClient.invalidateQueries({ queryKey: ['staff', 'setup'] })
  }, [queryClient])
}

/**
 * The open edit drawer lives in the URL (?edit=new or ?edit=12), pushed onto the history: the browser's (or
 * phone's) Back button closes it, and a reload keeps it open.
 */
export function useEditParam() {
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const navigate = useNavigate()
  const raw = params.get('edit')
  const editing: number | 'new' | null = raw === 'new' ? 'new' : Number(raw) > 0 ? Number(raw) : null

  return {
    editing,
    open: (id: number | 'new') => {
      const next = new URLSearchParams(params)
      next.set('edit', String(id))
      setParams(next, { state: { panel: true } })
    },
    close: () => {
      if ((location.state as { panel?: boolean } | null)?.panel) void navigate(-1)
      else {
        const next = new URLSearchParams(params)
        next.delete('edit')
        setParams(next, { replace: true })
      }
    },
  }
}

/**
 * Errors shown on a form: the client's own rules (after the first submit, then live while typing) plus what
 * the server said (until that field changes).
 */
export function mergeErrors<F extends string>(client: FormErrors<F>, server: FormErrors<F>): FormErrors<F> {
  const merged: FormErrors<F> = { ...server }
  for (const [field, error] of Object.entries(client) as [F, FieldError | undefined][]) {
    if (error) merged[field] = error
  }
  return merged
}

/** After a failed submit: focus the first field marked invalid (it also scrolls into view). */
export function useFocusFirstInvalid() {
  const formRef = useRef<HTMLFormElement>(null)
  const pending = useRef(false)
  useEffect(() => {
    if (!pending.current) return
    pending.current = false
    formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  })
  return { formRef, focusNextRender: () => { pending.current = true } }
}
