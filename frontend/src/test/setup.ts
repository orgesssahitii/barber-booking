import '@testing-library/jest-dom/vitest'
import { cleanup, configure } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, vi } from 'vitest'
import { server } from './server'

// Runs before every test file (vite.config.ts -> test.setupFiles).

// findBy…/waitFor give up after 1 s by default. With every test file running in parallel (and on a slow or busy
// CI machine) one step of a typed-in flow can take longer than that; 10 s only matters when something is wrong.
configure({ asyncUtilTimeout: 10_000 })

// jest-dom (imported above) adds DOM matchers to expect(): toBeInTheDocument, toHaveAccessibleDescription...

// Any request without a handler fails the test: a typo in a URL never silently "works".
// (MSW 3 calls it a "frame": HTTP requests and WebSocket messages alike.)
beforeAll(() => { server.listen({ onUnhandledFrame: 'error' }) })
afterEach(() => {
  cleanup() // unmount what the test rendered
  vi.useRealTimers() // renderWidget fixes the clock
  server.resetHandlers() // drop handlers a test added with server.use()
  server.events.removeAllListeners() // and request recorders (recordRequests)
})
afterAll(() => { server.close() })

// jsdom has <dialog> but not its methods yet: a minimal stand-in (open attribute + close event).
if (typeof HTMLDialogElement.prototype.showModal !== 'function') {
  HTMLDialogElement.prototype.showModal = function showModal(this: HTMLDialogElement) {
    this.setAttribute('open', '')
  }
  HTMLDialogElement.prototype.close = function close(this: HTMLDialogElement) {
    if (!this.hasAttribute('open')) return
    this.removeAttribute('open')
    this.dispatchEvent(new Event('close'))
  }
}
