// TypeScript mirrors of the backend DTOs (Application layer records, serialised as camelCase JSON).
// Keep these in step with the C# records named in each comment.

/** Shops/GetPublicShop/PublicShopDto */
export interface PublicShop {
  slug: string
  name: string
  timeZone: string
  phone: string | null
  email: string | null
  address: string | null
  latitude: number | null
  longitude: number | null
  descriptionSq: string | null
  descriptionEn: string | null
  instagramUrl: string | null
  facebookUrl: string | null
  heroImageUrl: string | null
  openingHours: OpeningHours[]
  departments: Department[]
}

/** DayOfWeek is serialised as a string ("Monday" ...), TimeOnly as "09:00:00". */
export interface OpeningHours {
  dayOfWeek: DayOfWeekName
  openTime: string
  closeTime: string
}

export type DayOfWeekName = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

export interface Department {
  id: number
  name: string
  nameEn: string | null
  sortOrder: number
  services: Service[]
  staff: StaffMember[]
}

export interface Service {
  id: number
  name: string
  nameEn: string | null
  description: string | null
  descriptionEn: string | null
  durationMinutes: number
  /** EUR. */
  price: number
}

export interface StaffMember {
  id: number
  displayName: string
  color: string
}
