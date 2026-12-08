import { useMemo, useSyncExternalStore } from 'react'

// The booking choices live in the page's query string (?department=1&service=3&staff=any&date=...).
// That gives three things for free: a refresh keeps your place, the browser's Back button goes back
// one step, and a URL can be shared.
//
// We don't need a router library for this: the MVC app owns the path (/sq/rezervo), we only read and
// write the query string. React's useSyncExternalStore subscribes a component to an outside value
// (here: window.location.search) and re-renders it when that value changes.

const listeners = new Set<() => void>()

function subscribe(onChange: () => void): () => void {
  listeners.add(onChange)
  window.addEventListener('popstate', onChange) // browser Back/Forward
  return () => {
    listeners.delete(onChange)
    window.removeEventListener('popstate', onChange)
  }
}

function getSnapshot(): string {
  return window.location.search
}

/** The current query string as URLSearchParams; the component re-renders when it changes. */
export function useSearchParams(): URLSearchParams {
  const search = useSyncExternalStore(subscribe, getSnapshot)
  return useMemo(() => new URLSearchParams(search), [search])
}

/** How many steps deep we are in history entries this widget pushed itself. */
interface WidgetHistoryState {
  bbDepth: number
}

function currentDepth(): number {
  const state = window.history.state as Partial<WidgetHistoryState> | null
  return typeof state?.bbDepth === 'number' ? state.bbDepth : 0
}

/**
 * Changes the query string. "push" adds a history entry (a new step: Back returns here), "replace"
 * changes the current one (e.g. picking another day should not fill the history).
 */
export function navigateSearch(params: URLSearchParams, mode: 'push' | 'replace'): void {
  const query = params.toString()
  const url = `${window.location.pathname}${query ? `?${query}` : ''}${window.location.hash}`
  if (url === `${window.location.pathname}${window.location.search}${window.location.hash}`) return

  if (mode === 'push') window.history.pushState({ bbDepth: currentDepth() + 1 } satisfies WidgetHistoryState, '', url)
  else window.history.replaceState({ bbDepth: currentDepth() } satisfies WidgetHistoryState, '', url)

  // pushState/replaceState do not fire popstate, so tell our subscribers ourselves.
  for (const listener of listeners) listener()
}

/**
 * True when the previous history entry is a step of this widget. Then the widget's Back button can
 * simply call history.back(); otherwise (page opened with a deep link) Back must not leave the page.
 */
export function canGoBackWithinWidget(): boolean {
  return currentDepth() > 0
}
