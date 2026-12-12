import { ApiError, type ApiClient } from './client'
import type {
  InvitationLink,
  SaveServiceBody,
  SaveStaffBody,
  ServiceCatalog,
  SettingsService,
  SettingsStaff,
  GalleryItem,
  ImagePurpose,
  ShopImages,
  ShopImageSlot,
  ShopProfile,
  ShopSettings,
  UpdateGalleryItemBody,
  UploadedImage,
  UpdateShopProfileBody,
  UpdateShopSettingsBody,
} from './settingsTypes'
import type {
  CalendarSetup,
  CustomerMatch,
  QuickAddBody,
  StaffAppointment,
  StaffMe,
  TimeOff,
  UpdateAppointmentBody,
} from './staffTypes'

// The staff dashboard's API (/api/staff). Two security details live here so screens never think about them:
//
// 1. Antiforgery. The login is a cookie, and browsers send cookies with requests that other sites start
//    too (cross-site request forgery). So every change (POST/PUT/PATCH/DELETE) must also carry a token in
//    the X-XSRF-TOKEN header. Another site cannot read that token (same-origin policy), so it cannot send it.
//    We fetch it once from GET /antiforgery; if the server says it is no longer valid (e.g. after the login
//    was renewed), we fetch a fresh one and try once more.
// 2. Expired login. A 401 means the cookie is gone or expired: we send the user to the login page, with
//    a return address so they land on the same calendar view afterwards.

export interface StaffApi {
  me(): Promise<StaffMe>
  setup(): Promise<CalendarSetup>
  setLanguage(language: 'sq' | 'en'): Promise<void>
  appointments(from: string, to: string, signal?: AbortSignal): Promise<StaffAppointment[]>
  appointment(id: number, signal?: AbortSignal): Promise<StaffAppointment>
  quickAdd(body: QuickAddBody): Promise<StaffAppointment>
  updateAppointment(id: number, body: UpdateAppointmentBody): Promise<StaffAppointment>
  searchCustomers(search: string, signal?: AbortSignal): Promise<CustomerMatch[]>
  timeOff(from: string, to: string, signal?: AbortSignal): Promise<TimeOff[]>
  /** A token for a plain HTML form post (logout), same antiforgery system as the header. */
  antiforgeryToken(): Promise<string>

  // Owner settings (the server answers 403 for everyone else).
  shopSettings(): Promise<ShopSettings>
  updateShopSettings(body: UpdateShopSettingsBody): Promise<ShopSettings>
  shopProfile(): Promise<ShopProfile>
  updateShopProfile(body: UpdateShopProfileBody): Promise<ShopProfile>
  serviceCatalog(): Promise<ServiceCatalog>
  createService(body: SaveServiceBody): Promise<SettingsService>
  updateService(id: number, body: SaveServiceBody): Promise<SettingsService>
  deleteService(id: number): Promise<void>
  staffList(): Promise<SettingsStaff[]>
  createStaff(body: SaveStaffBody): Promise<SettingsStaff>
  updateStaff(id: number, body: SaveStaffBody): Promise<SettingsStaff>
  createInvitation(staffId: number, email: string, language: 'sq' | 'en'): Promise<InvitationLink>
  revokeInvitation(staffId: number): Promise<SettingsStaff>
  uploadImage(file: File, purpose: ImagePurpose, onProgress?: (fraction: number) => void, signal?: AbortSignal): Promise<UploadedImage>
  discardImage(id: number): Promise<void>
  shopImages(): Promise<ShopImages>
  setShopImage(slot: ShopImageSlot, imageId: number): Promise<ShopImages>
  removeShopImage(slot: ShopImageSlot): Promise<ShopImages>
  gallery(): Promise<GalleryItem[]>
  /** peoplePermission is always sent as "true": the page only uploads once the owner ticked the box. */
  uploadGalleryPhoto(file: File, departmentId: number | null, onProgress?: (fraction: number) => void, signal?: AbortSignal): Promise<GalleryItem>
  updateGalleryPhoto(id: number, body: UpdateGalleryItemBody): Promise<GalleryItem>
  reorderGallery(ids: number[]): Promise<GalleryItem[]>
  deleteGalleryPhoto(id: number): Promise<void>
}

export function createStaffApi(client: ApiClient, onUnauthorized: () => void): StaffApi {
  let token: Promise<string> | null = null

  function fetchToken(): Promise<string> {
    token = client.get<{ token: string }>('/antiforgery').then((r) => r.token)
    // A failed fetch must not be cached: the next change asks again.
    token.catch(() => { token = null })
    return token
  }

  async function guard<T>(call: () => Promise<T>): Promise<T> {
    try {
      return await call()
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) onUnauthorized()
      throw error
    }
  }

  async function write<T>(method: string, path: string, body?: unknown): Promise<T> {
    const attempt = async (fresh: boolean) => {
      const value = fresh ? await fetchToken() : await (token ?? fetchToken())
      return client.send<T>(method, path, { body, headers: { 'X-XSRF-TOKEN': value } })
    }
    return guard(async () => {
      try {
        return await attempt(false)
      } catch (error) {
        if (error instanceof ApiError && error.code === 'antiforgery.invalid') return attempt(true)
        throw error
      }
    })
  }

  /** The antiforgery header and one retry with a fresh token, like write(). */
  async function upload<T>(path: string, form: FormData, onProgress?: (fraction: number) => void, signal?: AbortSignal): Promise<T> {
    const attempt = async (fresh: boolean) => {
      const value = fresh ? await fetchToken() : await (token ?? fetchToken())
      return client.upload<T>(path, form, { headers: { 'X-XSRF-TOKEN': value }, ...(onProgress ? { onProgress } : {}), ...(signal ? { signal } : {}) })
    }
    return guard(async () => {
      try {
        return await attempt(false)
      } catch (error) {
        if (error instanceof ApiError && error.code === 'antiforgery.invalid') return attempt(true)
        throw error
      }
    })
  }

  const get = <T>(path: string, params?: Record<string, string | number>, signal?: AbortSignal) =>
    guard(() => client.get<T>(path, params, signal))

  return {
    me: () => get('/me'),
    setup: () => get('/calendar-setup'),
    setLanguage: (language) => write('PUT', '/me/language', { language }),
    appointments: (from, to, signal) => get('/appointments', { from, to }, signal),
    appointment: (id, signal) => get(`/appointments/${id}`, undefined, signal),
    quickAdd: (body) => write('POST', '/appointments', body),
    updateAppointment: (id, body) => write('PATCH', `/appointments/${id}`, body),
    searchCustomers: (search, signal) => get('/customers', { search }, signal),
    timeOff: (from, to, signal) => get('/time-off', { from, to }, signal),
    antiforgeryToken: () => fetchToken(),

    shopSettings: () => get('/settings'),
    updateShopSettings: (body) => write('PUT', '/settings', body),
    shopProfile: () => get('/settings/profile'),
    updateShopProfile: (body) => write('PUT', '/settings/profile', body),
    serviceCatalog: () => get('/settings/services'),
    createService: (body) => write('POST', '/settings/services', body),
    updateService: (id, body) => write('PUT', `/settings/services/${id}`, body),
    deleteService: (id) => write('DELETE', `/settings/services/${id}`),
    staffList: () => get('/settings/staff'),
    createStaff: (body) => write('POST', '/settings/staff', body),
    updateStaff: (id, body) => write('PUT', `/settings/staff/${id}`, body),
    createInvitation: (staffId, email, language) => write('POST', `/settings/staff/${staffId}/invitation`, { email, language }),
    revokeInvitation: (staffId) => write('DELETE', `/settings/staff/${staffId}/invitation`),
    uploadImage: (file, purpose, onProgress, signal) => {
      const form = new FormData()
      form.append('file', file)
      form.append('purpose', purpose)
      return upload('/settings/images', form, onProgress, signal)
    },
    discardImage: (id) => write('DELETE', `/settings/images/${id}`),
    shopImages: () => get('/settings/profile/images'),
    setShopImage: (slot, imageId) => write('PUT', `/settings/profile/images/${slot}`, { imageId }),
    removeShopImage: (slot) => write('DELETE', `/settings/profile/images/${slot}`),
    gallery: () => get('/settings/gallery'),
    uploadGalleryPhoto: (file, departmentId, onProgress, signal) => {
      const form = new FormData()
      form.append('file', file)
      form.append('peoplePermission', 'true')
      if (departmentId !== null) form.append('departmentId', String(departmentId))
      return upload('/settings/gallery', form, onProgress, signal)
    },
    updateGalleryPhoto: (id, body) => write('PUT', `/settings/gallery/${id}`, body),
    reorderGallery: (ids) => write('PUT', '/settings/gallery/order', { ids }),
    deleteGalleryPhoto: (id) => write('DELETE', `/settings/gallery/${id}`),
  }
}
