// Port of Application/Settings/Profile/MapLocation.cs, so the profile page can show the pin it read (and an
// "Open in Google Maps" link to check it) while the owner types. The server checks again when saving.
// Same test cases as MapLocationTests.cs: keep both in step. Pure text work: the link is never opened.

export type MapLocation =
  | { status: 'empty' }
  | { status: 'found'; latitude: number; longitude: number }
  | { status: 'shortLink' | 'notGoogleMaps' | 'noCoordinates' }

const NUMBER = String.raw`-?\d{1,3}(?:\.\d+)?`
const PLAIN_PAIR = new RegExp(String.raw`^\s*(${NUMBER})\s*[,;\s]\s*(${NUMBER})\s*$`)
const PIN_DATA = new RegExp(String.raw`!3d(${NUMBER})!4d(${NUMBER})`)
const PATH_PAIR = new RegExp(String.raw`/(?:search|place)/(${NUMBER})\s*,\s*(${NUMBER})(?:[/?]|$)`)
const CENTRE = new RegExp(String.raw`@(${NUMBER}),(${NUMBER})`)
const GOOGLE_HOST = /^(?:www\.|maps\.)?google\.(?:[a-z]{2,3}|co\.[a-z]{2}|com\.[a-z]{2})$/
const SHORT_HOSTS = ['maps.app.goo.gl', 'goo.gl', 'g.co']
const QUERY_KEYS = ['q', 'query', 'll', 'destination', 'daddr', 'center']

const round6 = (n: number) => Math.round(n * 1e6) / 1e6

function checked(match: RegExpExecArray): MapLocation {
  const latitude = Number(match[1])
  const longitude = Number(match[2])
  if (Math.abs(latitude) > 90 || Math.abs(longitude) > 180) return { status: 'noCoordinates' }
  return { status: 'found', latitude: round6(latitude), longitude: round6(longitude) }
}

function decode(text: string): string {
  try {
    return decodeURIComponent(text.replace(/\+/g, ' '))
  } catch {
    return text
  }
}

export function parseMapLocation(text: string): MapLocation {
  const input = text.trim()
  if (!input) return { status: 'empty' }
  if (input.length > 2000) return { status: 'noCoordinates' }

  const plain = PLAIN_PAIR.exec(input)
  if (plain) return checked(plain)

  let url: URL
  try {
    url = new URL(input)
  } catch {
    return { status: 'noCoordinates' }
  }
  if (url.protocol !== 'https:' && url.protocol !== 'http:') return { status: 'noCoordinates' }

  const host = url.hostname.toLowerCase()
  if (SHORT_HOSTS.includes(host)) return { status: 'shortLink' }
  if (!GOOGLE_HOST.test(host)) return { status: 'notGoogleMaps' }

  const path = decode(url.pathname)
  const pin = PIN_DATA.exec(path)
  if (pin) return checked(pin)

  for (const part of url.search.replace(/^\?/, '').split('&')) {
    const equals = part.indexOf('=')
    if (equals <= 0) continue
    if (!QUERY_KEYS.includes(decode(part.slice(0, equals)).toLowerCase())) continue
    const pair = PLAIN_PAIR.exec(decode(part.slice(equals + 1)))
    if (pair) return checked(pair)
  }

  const inPath = PATH_PAIR.exec(path)
  if (inPath) return checked(inPath)

  const centre = CENTRE.exec(path)
  return centre ? checked(centre) : { status: 'noCoordinates' }
}

/** "42.6629, 21.1655": six decimals at most, a dot (what the field shows for a saved pin). */
export const formatLocation = (latitude: number, longitude: number) => `${String(round6(latitude))}, ${String(round6(longitude))}`

/** Opens the pin in Google Maps, so the owner can check it is the right door. */
export const mapsPreviewUrl = (latitude: number, longitude: number) =>
  `https://www.google.com/maps/search/?api=1&query=${String(latitude)},${String(longitude)}`
