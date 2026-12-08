import type { Language } from './mountConfig'
import { useApp } from './appContext'

// UI texts in both languages. The English dictionary is typed as "the same keys as Albanian", so a
// missing or misspelt translation is a compile error, not a blank label at runtime.

const sq = {
  'loading.shop': 'Duke ngarkuar…',
  'error.network': 'Nuk mund të lidhemi me serverin. Kontrolloni internetin dhe provoni përsëri.',
  'error.generic': 'Diçka shkoi keq. Provoni përsëri.',
  'button.retry': 'Provo përsëri',
  'step.department.title': 'Zgjidhni repartin',
} as const

type Dictionary = Record<keyof typeof sq, string>

const en: Dictionary = {
  'loading.shop': 'Loading…',
  'error.network': 'We could not reach the server. Check your connection and try again.',
  'error.generic': 'Something went wrong. Please try again.',
  'button.retry': 'Try again',
  'step.department.title': 'Choose a department',
}

const dictionaries: Record<Language, Dictionary> = { sq, en }

export type TextKey = keyof Dictionary

export function translate(language: Language, key: TextKey): string {
  return dictionaries[language][key]
}

/** Database fields come in Albanian (default) + optional English: English if present, else Albanian. */
export function pick(language: Language, albanian: string, english: string | null | undefined): string
export function pick(language: Language, albanian: string | null, english: string | null | undefined): string | null
export function pick(language: Language, albanian: string | null, english: string | null | undefined): string | null {
  return language === 'en' && english ? english : albanian
}

/** const { t, language } = useTexts(); t('button.retry') */
export function useTexts() {
  const { language } = useApp().config
  return {
    language,
    t: (key: TextKey) => translate(language, key),
    pick: (albanian: string, english: string | null | undefined) => pick(language, albanian, english),
  }
}
