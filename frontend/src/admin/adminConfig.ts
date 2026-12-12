import type { Language } from '../shared/mountConfig'

// What the /admin MVC page tells the dashboard through data-* attributes (Views/Dashboard/Index.cshtml).

/** An image with its pixel size (width/height attributes reserve the space: no layout shift). */
export interface BrandImage {
  url: string
  width: number
  height: number
}

export interface AdminConfig {
  /** The language the user last chose (remembered on their login); they can switch in the app. */
  language: Language
  /** Where the dashboard lives: React Router's basename ("/admin"). */
  basePath: string
  apiBase: string
  hubUrl: string
  loginUrl: string
  logoutUrls: Record<Language, string>
  siteUrls: Record<Language, string>
  /** Shop logo for the dark top bar (BrandAssets.LogoFor on the server); null = the shop name as text. */
  logo: BrandImage | null
  /** Icon shown instead of the logo on phones; null = the logo, smaller. */
  logoMark: BrandImage | null
  /** The default brand files (wwwroot/images/brand), shown on the Profile page while nothing is uploaded. */
  defaultLogo: BrandImage | null
  defaultLogoMark: BrandImage | null
}

function readImage(url: string | undefined, width: string | undefined, height: string | undefined): BrandImage | null {
  const w = Number(width)
  const h = Number(height)
  return url && w > 0 && h > 0 ? { url, width: w, height: h } : null
}

export function readAdminConfig(element: HTMLElement): AdminConfig {
  const d = element.dataset
  const required = (value: string | undefined, name: string) => {
    if (!value) throw new Error(`#${element.id}: data-${name} is required.`)
    return value
  }
  return {
    language: d.language === 'en' ? 'en' : 'sq',
    basePath: required(d.basePath, 'base-path').replace(/\/+$/, ''),
    apiBase: required(d.apiBase, 'api-base').replace(/\/+$/, ''),
    hubUrl: required(d.hubUrl, 'hub-url'),
    loginUrl: required(d.loginUrl, 'login-url'),
    logoutUrls: { sq: d.logoutUrlSq ?? '/sq/dalje', en: d.logoutUrlEn ?? '/en/logout' },
    siteUrls: { sq: d.siteUrlSq ?? '/sq', en: d.siteUrlEn ?? '/en' },
    logo: readImage(d.logoUrl, d.logoWidth, d.logoHeight),
    logoMark: readImage(d.logoMarkUrl, d.logoMarkWidth, d.logoMarkHeight),
    defaultLogo: readImage(d.defaultLogoUrl, d.defaultLogoWidth, d.defaultLogoHeight),
    defaultLogoMark: readImage(d.defaultLogoMarkUrl, d.defaultLogoMarkWidth, d.defaultLogoMarkHeight),
  }
}
