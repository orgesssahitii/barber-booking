import type { ShopProfile, UpdateShopProfileBody } from '../../api/settingsTypes'
import { normalizePhone } from '../../shared/phone'
import { formatLocation, parseMapLocation } from './mapLocation'
import type { FieldError, FormErrors } from './settingsRules'

// The shop profile form + the server's rules (Application/Settings/Profile). Pure: unit-tested.

export interface ProfileForm {
  name: string
  phone: string
  email: string
  address: string
  descriptionSq: string
  descriptionEn: string
  instagramUrl: string
  facebookUrl: string
  tikTokUrl: string
  mapLocation: string
}

export type ProfileField = keyof ProfileForm
export const PROFILE_FIELDS: ProfileField[] = ['name', 'phone', 'email', 'address', 'descriptionSq', 'descriptionEn',
  'instagramUrl', 'facebookUrl', 'tikTokUrl', 'mapLocation']

/** Lengths = the database columns. */
export const PROFILE_MAX = { name: 200, phone: 30, email: 256, address: 300, description: 2000, url: 500 } as const

export type SocialNetwork = 'instagram' | 'facebook' | 'tiktok'

/** Same lists as SocialLinks.cs. */
export const SOCIAL_HOSTS: Record<SocialNetwork, string[]> = {
  instagram: ['instagram.com', 'www.instagram.com'],
  facebook: ['facebook.com', 'www.facebook.com', 'm.facebook.com', 'web.facebook.com', 'fb.com', 'www.fb.com'],
  tiktok: ['tiktok.com', 'www.tiktok.com'],
}

/**
 * A link labelled "Instagram" on the website must go to Instagram: https, no user:password@ part (which would
 * hide the real host), no port, a host of that network and a page path. Mirrors SocialLinks.Normalize.
 */
export function isSocialLink(text: string, network: SocialNetwork): boolean {
  const input = text.trim()
  if (!input || input.length > PROFILE_MAX.url) return false
  let url: URL
  try {
    url = new URL(input)
  } catch {
    return false
  }
  return url.protocol === 'https:'
    && !url.username && !url.password
    && url.port === ''
    && SOCIAL_HOSTS[network].includes(url.hostname.toLowerCase())
    && url.pathname.replace(/\//g, '').length > 0
}

export function profileForm(profile: ShopProfile): ProfileForm {
  return {
    name: profile.name,
    phone: profile.phone ?? '',
    email: profile.email ?? '',
    address: profile.address ?? '',
    descriptionSq: profile.descriptionSq ?? '',
    descriptionEn: profile.descriptionEn ?? '',
    instagramUrl: profile.instagramUrl ?? '',
    facebookUrl: profile.facebookUrl ?? '',
    tikTokUrl: profile.tikTokUrl ?? '',
    mapLocation: profile.latitude !== null && profile.longitude !== null ? formatLocation(profile.latitude, profile.longitude) : '',
  }
}

function text(value: string, max: number, required = false): FieldError | undefined {
  const trimmed = value.trim()
  if (required && !trimmed) return { key: 'error.required' }
  if (trimmed.length > max) return { key: 'error.tooLong', params: { max } }
  return undefined
}

const social = (value: string, network: SocialNetwork): FieldError | undefined =>
  !value.trim() || isSocialLink(value, network) ? undefined : { key: `profile.error.${network}` }

function location(value: string): FieldError | undefined {
  switch (parseMapLocation(value).status) {
    case 'empty':
    case 'found':
      return undefined
    case 'shortLink':
      return { key: 'profile.error.shortLink' }
    case 'notGoogleMaps':
      return { key: 'profile.error.notGoogleMaps' }
    case 'noCoordinates':
      return { key: 'profile.error.noCoordinates' }
  }
}

export function validateProfile(form: ProfileForm): FormErrors<ProfileField> {
  const phone = form.phone.trim()
  const email = form.email.trim()
  return {
    name: text(form.name, PROFILE_MAX.name, true),
    phone: phone && (phone.length > PROFILE_MAX.phone || normalizePhone(phone) === null) ? { key: 'profile.error.phone' } : undefined,
    email: email && (email.length > PROFILE_MAX.email || !/^[^\s@]+@[^\s@]+$/.test(email)) ? { key: 'error.email' } : undefined,
    address: text(form.address, PROFILE_MAX.address),
    descriptionSq: text(form.descriptionSq, PROFILE_MAX.description),
    descriptionEn: text(form.descriptionEn, PROFILE_MAX.description),
    instagramUrl: social(form.instagramUrl, 'instagram'),
    facebookUrl: social(form.facebookUrl, 'facebook'),
    tikTokUrl: social(form.tikTokUrl, 'tiktok'),
    mapLocation: location(form.mapLocation),
  }
}

/** Trimmed; the server turns empty text into "not set". */
export function profileBody(form: ProfileForm): UpdateShopProfileBody {
  const body = { ...form }
  for (const field of PROFILE_FIELDS) body[field] = form[field].trim()
  return body
}
