// Reordering the gallery: pure list maths, so the page and the tests agree on it.

/** The list with the item at `from` moved to `to` (both clamped to the list). */
export function moveItem<T>(items: readonly T[], from: number, to: number): T[] {
  const result = [...items]
  if (from < 0 || from >= items.length) return result
  const target = Math.max(0, Math.min(items.length - 1, to))
  const [item] = result.splice(from, 1)
  if (item !== undefined) result.splice(target, 0, item)
  return result
}

