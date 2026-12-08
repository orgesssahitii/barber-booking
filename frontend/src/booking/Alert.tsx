import type { ReactNode } from 'react'

/**
 * An error box. role="alert": screen readers read it out as soon as it appears. It also takes keyboard
 * focus, because it usually replaces the button that had it (otherwise focus would fall back to the top
 * of the page).
 */
export function Alert({ children }: { children: ReactNode }) {
  return (
    <div className="bb-alert" role="alert" tabIndex={-1} ref={focusOnMount}>
      {children}
    </div>
  )
}

/**
 * Defined outside the component so it is the same function on every render: React then calls it only
 * when the element appears (an inline arrow would be "new" each render and refocus every time).
 */
function focusOnMount(element: HTMLElement | null) {
  element?.focus()
}