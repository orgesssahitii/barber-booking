// The MVC page tells the React app what to show through data-* attributes on the element React mounts
// into. This keeps the server in charge of routing, language and the shop; React only reads them.
//
//   <div id="booking-root" data-shop-slug="olluri-hair" data-language="sq"
//        data-api-base="/api/public" data-mode="book"></div>

export type Language = 'sq' | 'en'

export type MountMode = 'book' | 'manage'

export interface MountConfig {
  shopSlug: string
  language: Language
  /** Base path of the public API, without a trailing slash, e.g. "/api/public". */
  apiBase: string
  mode: MountMode
  /** The appointment's manage token (mode "manage" only). */
  manageToken: string | null
}

export function readMountConfig(element: HTMLElement): MountConfig {
  // element.dataset turns data-shop-slug into dataset.shopSlug.
  const { shopSlug, language, apiBase, mode, token } = element.dataset

  if (!shopSlug) throw new Error(`#${element.id}: data-shop-slug is required.`)
  if (!apiBase) throw new Error(`#${element.id}: data-api-base is required.`)

  const resolvedMode: MountMode = mode === 'manage' ? 'manage' : 'book'
  if (resolvedMode === 'manage' && !token) throw new Error(`#${element.id}: data-token is required in manage mode.`)

  return {
    shopSlug,
    // Albanian is the site's default language; anything unexpected falls back to it.
    language: language === 'en' ? 'en' : 'sq',
    apiBase: apiBase.replace(/\/+$/, ''),
    mode: resolvedMode,
    manageToken: resolvedMode === 'manage' ? (token ?? null) : null,
  }
}
