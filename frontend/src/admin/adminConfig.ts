import type { Language } from '../shared/mountConfig'

// What the /admin MVC page tells the dashboard through data-* attributes (Views/Dashboard/Index.cshtml).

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
  }
}
