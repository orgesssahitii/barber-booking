import { describe, expect, it } from 'vitest'
import { ApiError, NetworkError } from '../../api/client'
import { checkImageFile, MAX_IMAGE_BYTES, uploadErrorKey } from './imageRules'

const file = (name: string, type: string, size = 1000) => {
  const f = new File(['x'], name, { type })
  Object.defineProperty(f, 'size', { value: size })
  return f
}

describe('checkImageFile', () => {
  it.each([['a.jpg', 'image/jpeg'], ['a.png', 'image/png'], ['a.webp', 'image/webp'], ['a.JPEG', '']])('accepts %s', (name, type) => {
    expect(checkImageFile(file(name, type))).toBeNull()
  })

  it.each([['logo.svg', 'image/svg+xml'], ['a.gif', 'image/gif'], ['a.heic', 'image/heic'], ['cv.pdf', 'application/pdf'], ['noext', '']])(
    'refuses %s', (name, type) => { expect(checkImageFile(file(name, type))).toBe('images.error.type') })

  it('refuses files over 10 MB', () => {
    expect(checkImageFile(file('a.jpg', 'image/jpeg', MAX_IMAGE_BYTES))).toBeNull()
    expect(checkImageFile(file('a.jpg', 'image/jpeg', MAX_IMAGE_BYTES + 1))).toBe('images.error.size')
  })
})

describe('uploadErrorKey', () => {
  it('maps the server codes', () => {
    expect(uploadErrorKey(new ApiError(400, { code: 'image.unsupported_type' }))).toBe('images.error.type')
    expect(uploadErrorKey(new ApiError(413, { code: 'image.too_large' }))).toBe('images.error.size')
    expect(uploadErrorKey(new ApiError(429, { code: 'rate_limit.exceeded' }))).toBe('images.error.rate')
    expect(uploadErrorKey(new NetworkError(null))).toBe('error.network')
    expect(uploadErrorKey(new ApiError(500, {}))).toBe('error.generic')
  })
})
