import { describe, expect, it } from 'vitest'
import { formatLocation, parseMapLocation } from './mapLocation'

// Same cases as backend/tests/BarberBooking.UnitTests/Settings/MapLocationTests.cs.
describe('parseMapLocation', () => {
  it.each([
    ['42.6629, 21.1655', 42.6629, 21.1655],
    ['  42.6629,21.1655 ', 42.6629, 21.1655],
    ['42.6629 21.1655', 42.6629, 21.1655],
    ['42.6629; 21.1655', 42.6629, 21.1655],
    ['-33.8568, 151.2153', -33.8568, 151.2153],
    ['42.66293456789, 21.16551234567', 42.662935, 21.165512],
    ['https://www.google.com/maps/place/Olluri+Hair/@42.6600,21.1600,17z/data=!3m1!4b1!4m6!3m5!1s0x0:0x0!8m2!3d42.6629!4d21.1655!16s', 42.6629, 21.1655],
    ['https://www.google.com/maps/@42.6629,21.1655,17z', 42.6629, 21.1655],
    ['https://www.google.com/maps?q=42.6629,21.1655', 42.6629, 21.1655],
    ['https://maps.google.com/?q=42.6629%2C21.1655', 42.6629, 21.1655],
    ['https://www.google.com/maps/search/?api=1&query=42.6629,21.1655', 42.6629, 21.1655],
    ['https://www.google.com/maps/dir/?api=1&destination=42.6629,21.1655', 42.6629, 21.1655],
    ['https://www.google.com/maps?ll=42.6629,21.1655&z=16', 42.6629, 21.1655],
    ['https://www.google.com/maps/search/42.6629,+21.1655', 42.6629, 21.1655],
    ['https://www.google.com/maps/place/42.6629,21.1655/', 42.6629, 21.1655],
    ['https://www.google.al/maps/@42.6629,21.1655,15z', 42.6629, 21.1655],
    ['https://www.google.co.uk/maps?q=42.6629,21.1655', 42.6629, 21.1655],
  ])('reads %s', (text, latitude, longitude) => {
    expect(parseMapLocation(text)).toEqual({ status: 'found', latitude, longitude })
  })

  it.each(['', '   '])('empty means no map (%j)', (text) => {
    expect(parseMapLocation(text).status).toBe('empty')
  })

  it.each(['https://maps.app.goo.gl/AbCdEf123', 'https://goo.gl/maps/AbCdEf123'])('explains short links: %s', (text) => {
    expect(parseMapLocation(text).status).toBe('shortLink')
  })

  it.each([
    'https://www.openstreetmap.org/#map=17/42.6629/21.1655',
    'https://evil.example/maps/@42.6629,21.1655,17z',
    'https://google.com.evil.example/maps/@42.6629,21.1655,17z',
  ])('refuses other sites: %s', (text) => {
    expect(parseMapLocation(text).status).toBe('notGoogleMaps')
  })

  it.each([
    'Rr. Fadil Vata 57, Prishtinë',
    '91, 21',
    '42.66, 181',
    'https://www.google.com/maps/place/Olluri+Hair',
    'https://www.google.com/maps?q=Olluri+Hair',
    'javascript:alert(1)',
  ])('finds no coordinates in %s', (text) => {
    expect(parseMapLocation(text).status).toBe('noCoordinates')
  })

  it('formats with at most six decimals', () => {
    expect(formatLocation(42.6629, -21.1655123)).toBe('42.6629, -21.165512')
  })
})
