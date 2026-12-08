import { describe, expect, it } from 'vitest'
import { manageUrl, readMountConfig } from './mountConfig'

function element(attributes: Record<string, string>): HTMLElement {
  const div = document.createElement('div')
  div.id = 'booking-root'
  for (const [name, value] of Object.entries(attributes)) div.setAttribute(name, value)
  return div
}

describe('readMountConfig', () => {
  it('reads shop, language and API base from data attributes', () => {
    const config = readMountConfig(
      element({ 'data-shop-slug': 'olluri-hair', 'data-language': 'en', 'data-api-base': '/api/public/' }),
    )

    expect(config).toEqual({
      shopSlug: 'olluri-hair',
      language: 'en',
      apiBase: '/api/public',
      mode: 'book',
      manageToken: null,
      manageUrlTemplate: null,
      bookingUrl: null,
    })
  })

  it('builds the manage link from the template', () => {
    const config = readMountConfig(
      element({ 'data-shop-slug': 's', 'data-api-base': '/api', 'data-manage-url': '/sq/rezervimi/{token}' }),
    )
    expect(manageUrl(config, 'a-b_c')).toBe('/sq/rezervimi/a-b_c')
  })

  it('falls back to Albanian for a missing or unknown language', () => {
    const config = readMountConfig(element({ 'data-shop-slug': 's', 'data-api-base': '/api', 'data-language': 'de' }))
    expect(config.language).toBe('sq')
  })

  it('reads the token in manage mode', () => {
    const config = readMountConfig(
      element({
        'data-shop-slug': 's',
        'data-api-base': '/api',
        'data-mode': 'manage',
        'data-token': 'abc',
        'data-booking-url': '/sq/rezervo',
      }),
    )
    expect(config).toMatchObject({ mode: 'manage', manageToken: 'abc', bookingUrl: '/sq/rezervo' })
  })

  it('fails loudly when a required attribute is missing', () => {
    expect(() => readMountConfig(element({ 'data-api-base': '/api' }))).toThrow(/data-shop-slug/)
    expect(() => readMountConfig(element({ 'data-shop-slug': 's', 'data-api-base': '/api', 'data-mode': 'manage' }))).toThrow(
      /data-token/,
    )
  })
})
