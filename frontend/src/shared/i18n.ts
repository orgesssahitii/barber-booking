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

  'button.continue': 'Vazhdo',
  'details.name': 'Emri dhe mbiemri',
  'details.phone': 'Numri i telefonit',
  'details.phone.hint': 'P.sh. 044 123 456 ose +383 44 123 456',
  'details.email': 'Email (opsional)',
  'details.email.hint': 'Për konfirmimin dhe kujtesën.',
  'details.notes': 'Shënime (opsionale)',
  'details.notes.hint': 'P.sh. alergji ose një kërkesë e veçantë.',
  'details.honeypot': 'Lëreni bosh këtë fushë',
  'details.name.required': 'Ju lutemi shkruani emrin tuaj.',
  'details.name.tooLong': 'Emri është shumë i gjatë (deri në 150 shkronja).',
  'details.phone.required': 'Ju lutemi shkruani numrin e telefonit.',
  'details.phone.invalid': 'Numri nuk duket i saktë. Shkruajeni si 044 123 456 ose +383 44 123 456.',
  'details.email.invalid': 'Email-i nuk duket i saktë, p.sh. emri@shembull.com.',
  'details.notes.tooLong': 'Shënimet janë shumë të gjata (deri në 500 shkronja).',
  'details.errors.one': 'Ju lutemi korrigjoni 1 fushë.',
  'details.errors.other': 'Ju lutemi korrigjoni {count} fusha.',

  'step.summary.title': 'Kontrolloni dhe konfirmoni',
  'summary.service': 'Shërbimi',
  'summary.staff': 'Stilisti',
  'summary.when': 'Data dhe ora',
  'summary.price': 'Çmimi',
  'summary.name': 'Emri',
  'summary.phone': 'Telefoni',
  'summary.email': 'Email',
  'summary.notes': 'Shënime',
  'summary.anyStaff': 'Stilisti i parë i lirë',
  'summary.payAtShop': 'Pagesa bëhet në sallon.',
  'button.confirm': 'Konfirmo rezervimin',
  'button.confirming': 'Duke rezervuar…',
  'button.editDetails': 'Ndrysho të dhënat',
  'error.slotTaken': 'Dikush sapo e rezervoi këtë orë. Zgjidhni një orë tjetër:',
  'error.slotTaken.none': 'Dikush sapo e rezervoi këtë orë dhe këtë ditë nuk ka më orare të lira.',
  'error.time': 'Kjo orë nuk mund të rezervohet më. Ju lutemi zgjidhni një orë tjetër.',
  'error.rateLimited': 'Shumë përpjekje. Ju lutemi prisni një minutë dhe provoni përsëri.',
  'button.otherTime': 'Zgjidhni një orë tjetër',
  'slot.picked': 'Ora u ndryshua në {time}. Kontrolloni dhe konfirmoni.',

  'confirm.title': 'Rezervimi u konfirmua',
  'confirm.lead': 'Faleminderit, {name}! Ju presim.',
  'confirm.address': 'Adresa',
  'confirm.manageHint': 'Ruajeni këtë lidhje: me të mund ta anuloni rezervimin ose ta ndryshoni orën.',
  'button.addToCalendar': 'Shto në kalendar',
  'button.manage': 'Menaxho rezervimin',
  'button.bookAnother': 'Rezervo një termin tjetër',
  'ics.staff': 'Stilisti: {name}',
  'ics.manage': 'Menaxho rezervimin: {url}',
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

  'button.continue': 'Continue',
  'details.name': 'Full name',
  'details.phone': 'Phone number',
  'details.phone.hint': 'e.g. 044 123 456 or +383 44 123 456',
  'details.email': 'Email (optional)',
  'details.email.hint': 'For the confirmation and a reminder.',
  'details.notes': 'Notes (optional)',
  'details.notes.hint': 'e.g. allergies or a special request.',
  'details.honeypot': 'Leave this field empty',
  'details.name.required': 'Please enter your name.',
  'details.name.tooLong': 'The name is too long (150 characters at most).',
  'details.phone.required': 'Please enter your phone number.',
  'details.phone.invalid': 'This number does not look right. Write it like 044 123 456 or +383 44 123 456.',
  'details.email.invalid': 'This email does not look right, e.g. name@example.com.',
  'details.notes.tooLong': 'The notes are too long (500 characters at most).',
  'details.errors.one': 'Please correct 1 field.',
  'details.errors.other': 'Please correct {count} fields.',

  'step.summary.title': 'Check and confirm',
  'summary.service': 'Service',
  'summary.staff': 'Stylist',
  'summary.when': 'Date and time',
  'summary.price': 'Price',
  'summary.name': 'Name',
  'summary.phone': 'Phone',
  'summary.email': 'Email',
  'summary.notes': 'Notes',
  'summary.anyStaff': 'First available stylist',
  'summary.payAtShop': 'You pay at the salon.',
  'button.confirm': 'Confirm booking',
  'button.confirming': 'Booking…',
  'button.editDetails': 'Edit details',
  'error.slotTaken': 'Someone just booked this time. Please pick another one:',
  'error.slotTaken.none': 'Someone just booked this time, and there are no more free times this day.',
  'error.time': 'This time can no longer be booked. Please choose another one.',
  'error.rateLimited': 'Too many attempts, please wait a minute and try again.',
  'button.otherTime': 'Choose another time',
  'slot.picked': 'Time changed to {time}. Check and confirm.',

  'confirm.title': 'Your booking is confirmed',
  'confirm.lead': 'Thank you, {name}! We look forward to seeing you.',
  'confirm.address': 'Address',
  'confirm.manageHint': 'Keep this link: you can use it to cancel the booking or change the time.',
  'button.addToCalendar': 'Add to calendar',
  'button.manage': 'Manage booking',
  'button.bookAnother': 'Book another appointment',
  'ics.staff': 'Stylist: {name}',
  'ics.manage': 'Manage your booking: {url}',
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
