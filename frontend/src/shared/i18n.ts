import type { Language } from './mountConfig'
import { useApp } from './appContext'

// UI texts in both languages. The English dictionary is typed as "the same keys as Albanian", so a
// missing or misspelt translation is a compile error, not a blank label at runtime.
// Placeholders in braces are filled in by t(): t('progress', { step: 2, total: 6 }).

const sq = {
  'loading.shop': 'Duke ngarkuar…',
  'error.network': 'Nuk mund të lidhemi me serverin. Kontrolloni internetin dhe provoni përsëri.',
  'error.generic': 'Diçka shkoi keq. Provoni përsëri.',
  'button.retry': 'Provo përsëri',
  'button.back': 'Kthehu',
  'progress': 'Hapi {step} nga {total}',
  'progress.label': 'Përparimi i rezervimit',

  'step.department.title': 'Zgjidhni repartin',
  'step.service.title': 'Zgjidhni shërbimin',
  'step.staff.title': 'Zgjidhni stilistin',
  'step.datetime.title': 'Zgjidhni datën dhe orën',
  'step.details.title': 'Të dhënat tuaja',

  'department.services.one': '1 shërbim',
  'department.services.other': '{count} shërbime',
  'department.from': 'nga {price}',

  'staff.any': 'Kushdo që është i lirë',
  'staff.any.hint': 'Ju rezervojmë te stilisti që është i lirë në atë orë.',

  'date.label': 'Data',
  'date.today': 'Sot',
  'date.closed': 'Mbyllur',
  'slots.label': 'Oraret e lira për {date}',
  'slots.morning': 'Paradite',
  'slots.afternoon': 'Pasdite',
  'slots.evening': 'Mbrëmje',
  'slots.loading': 'Duke ngarkuar oraret e lira…',
  'slots.empty': 'Nuk ka orare të lira këtë ditë. Provoni ditën tjetër.',
  'slots.nextFreeDay': 'Shko te dita e parë me orare të lira',
  'slots.searching': 'Duke kërkuar…',
  'slots.noneSoon': 'Nuk ka orare të lira në dy javët e ardhshme. Na telefononi dhe ne ju gjejmë një termin.',
  'button.call': 'Na telefononi',

  'details.next': 'Këtu vazhdon me të dhënat tuaja (emri dhe telefoni).',
} as const

type Dictionary = Record<keyof typeof sq, string>

const en: Dictionary = {
  'loading.shop': 'Loading…',
  'error.network': 'We could not reach the server. Check your connection and try again.',
  'error.generic': 'Something went wrong. Please try again.',
  'button.retry': 'Try again',
  'button.back': 'Back',
  'progress': 'Step {step} of {total}',
  'progress.label': 'Booking progress',

  'step.department.title': 'Choose a department',
  'step.service.title': 'Choose a service',
  'step.staff.title': 'Choose your stylist',
  'step.datetime.title': 'Choose a date and time',
  'step.details.title': 'Your details',

  'department.services.one': '1 service',
  'department.services.other': '{count} services',
  'department.from': 'from {price}',

  'staff.any': 'Anyone available',
  'staff.any.hint': 'We book you with whoever is free at that time.',

  'date.label': 'Date',
  'date.today': 'Today',
  'date.closed': 'Closed',
  'slots.label': 'Free times on {date}',
  'slots.morning': 'Morning',
  'slots.afternoon': 'Afternoon',
  'slots.evening': 'Evening',
  'slots.loading': 'Loading free times…',
  'slots.empty': 'No free times this day, try the next day.',
  'slots.nextFreeDay': 'Go to the next day with free times',
  'slots.searching': 'Searching…',
  'slots.noneSoon': 'No free times in the next two weeks. Call us and we will find you a time.',
  'button.call': 'Call us',

  'details.next': 'This is where you continue with your details (name and phone).',
}

const dictionaries: Record<Language, Dictionary> = { sq, en }

export type TextKey = keyof Dictionary
export type TextParams = Record<string, string | number>

export function translate(language: Language, key: TextKey, params?: TextParams): string {
  const text = dictionaries[language][key]
  if (!params) return text
  return text.replace(/\{(\w+)\}/g, (match, name: string) => (name in params ? String(params[name]) : match))
}

/** Database fields come in Albanian (default) + optional English: English if present, else Albanian. */
export function pick(language: Language, albanian: string, english: string | null | undefined): string
export function pick(language: Language, albanian: string | null, english: string | null | undefined): string | null
export function pick(language: Language, albanian: string | null, english: string | null | undefined): string | null {
  return language === 'en' && english ? english : albanian
}

/** const { t, pick, language } = useTexts(); t('button.retry') */
export function useTexts() {
  const { language } = useApp().config
  return {
    language,
    t: (key: TextKey, params?: TextParams) => translate(language, key, params),
    pick: (albanian: string, english: string | null | undefined) => pick(language, albanian, english),
  }
}
