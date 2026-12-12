import { ApiError, NetworkError } from '../../api/client'
import type { SettingsTextKey } from './settingsTexts'

// Quick checks before an upload starts, so the owner hears at once about a 40 MB photo or a PDF. Only a
// convenience: the server decides by the file's content (a renamed file passes here and is refused there).

export const MAX_IMAGE_BYTES = 10 * 1024 * 1024
export const IMAGE_ACCEPT = 'image/jpeg,image/png,image/webp'
const TYPES = ['image/jpeg', 'image/png', 'image/webp']
const EXTENSIONS = /\.(jpe?g|png|webp)$/i

export function checkImageFile(file: File): SettingsTextKey | null {
  // Some systems give no type: then the name decides (the server checks the content anyway).
  const typeOk = file.type ? TYPES.includes(file.type) : EXTENSIONS.test(file.name)
  if (!typeOk) return 'images.error.type'
  if (file.size > MAX_IMAGE_BYTES) return 'images.error.size'
  if (file.size === 0) return 'images.error.unreadable'
  return null
}

/** The server's answer to an upload, as a message for the owner. */
export function uploadErrorKey(error: unknown): SettingsTextKey {
  if (error instanceof NetworkError) return 'error.network'
  if (!(error instanceof ApiError)) return 'error.generic'
  switch (error.code) {
    case 'image.unsupported_type': return 'images.error.type'
    case 'image.too_large': return 'images.error.size'
    case 'image.unreadable': return 'images.error.unreadable'
    case 'image.too_small': return 'images.error.small'
    case 'image.too_many_pixels': return 'images.error.pixels'
    case 'rate_limit.exceeded': return 'images.error.rate'
    default: return 'error.generic'
  }
}

/** "2.4 MB" for the progress text. */
export const megabytes = (bytes: number) => `${(bytes / 1024 / 1024).toFixed(1)} MB`
