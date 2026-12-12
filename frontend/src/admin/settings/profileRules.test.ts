import { describe, expect, it } from 'vitest'
import type { ShopProfile } from '../../api/settingsTypes'
import { isSocialLink, profileBody, profileForm, validateProfile } from './profileRules'

const profile: ShopProfile = {
  name: 'Olluri Hair', phone: '+383 48 100 040', email: null, address: 'Rr. Fadil Vata 57, Prishtinë',
  descriptionSq: 'Sallon.', descriptionEn: null, instagramUrl: 'https://www.instagram.com/ollurihair/',
  facebookUrl: null, tikTokUrl: null, latitude: 42.6629, longitude: 21.1655,
}

// Same cases as backend/tests/BarberBooking.UnitTests/Settings/SocialLinksTests.cs.
describe('isSocialLink', () => {
  it.each(['https://www.instagram.com/ollurihair/', ' https://instagram.com/ollurihair ', 'https://WWW.Instagram.com/ollurihair'])(
    'accepts %s', (url) => { expect(isSocialLink(url, 'instagram')).toBe(true) })

  it.each([
    'http://www.instagram.com/ollurihair',
    'javascript:alert(1)',
    'www.instagram.com/ollurihair',
    'https://www.instagram.com/',
    'https://instagram.com@evil.example/ollurihair',
    'https://www.instagram.com.evil.example/ollurihair',
    'https://www.instagram.com:8443/ollurihair',
    'https://www.facebook.com/ollurihair',
  ])('refuses %s', (url) => { expect(isSocialLink(url, 'instagram')).toBe(false) })

  it('knows each network', () => {
    expect(isSocialLink('https://m.facebook.com/ollurihair', 'facebook')).toBe(true)
    expect(isSocialLink('https://www.tiktok.com/@ollurihair', 'tiktok')).toBe(true)
    expect(isSocialLink('https://www.tiktok.com/@ollurihair', 'facebook')).toBe(false)
  })
})

describe('profile form', () => {
  it('starts from the saved profile, the pin as "lat, lng"', () => {
    const form = profileForm(profile)
    expect(form.mapLocation).toBe('42.6629, 21.1655')
    expect(form.email).toBe('')
    expect(validateProfile(form)).toEqual(Object.fromEntries(Object.keys(form).map((k) => [k, undefined])))
  })

  it('no pin = empty location field', () => {
    expect(profileForm({ ...profile, latitude: null, longitude: null }).mapLocation).toBe('')
  })

  it('reports every bad field', () => {
    const errors = validateProfile({
      ...profileForm(profile),
      name: ' ',
      phone: '12',
      email: 'nope',
      address: 'x'.repeat(301),
      instagramUrl: 'http://instagram.com/x',
      facebookUrl: 'https://evil.example/x',
      tikTokUrl: 'tiktok.com/@x',
      mapLocation: 'https://maps.app.goo.gl/abc',
    })
    expect(errors).toMatchObject({
      name: { key: 'error.required' },
      phone: { key: 'profile.error.phone' },
      email: { key: 'error.email' },
      address: { key: 'error.tooLong', params: { max: 300 } },
      instagramUrl: { key: 'profile.error.instagram' },
      facebookUrl: { key: 'profile.error.facebook' },
      tikTokUrl: { key: 'profile.error.tiktok' },
      mapLocation: { key: 'profile.error.shortLink' },
    })
  })

  it('sends trimmed text, empty fields included (= cleared)', () => {
    expect(profileBody({ ...profileForm(profile), name: '  Olluri  ', mapLocation: ' ' })).toMatchObject({
      name: 'Olluri', mapLocation: '', email: '', facebookUrl: '',
    })
  })
})
