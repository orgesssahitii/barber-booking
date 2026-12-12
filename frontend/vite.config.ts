/// <reference types="vitest/config" />
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// The React parts of the site are "islands" inside server-rendered MVC pages, not a single-page app
// with its own index.html. Each island has an entry file; the MVC page loads the entry it needs.
//   booking - booking widget on /sq/rezervo, /en/booking and the manage-booking page
//   admin   - staff dashboard on /admin (React Router inside, basename /admin)
const entries = {
  booking: 'src/entries/booking.tsx',
  admin: 'src/entries/admin.tsx',
}

// Where `npm run build` writes: the MVC app's wwwroot, served at /app/.
const outDir = fileURLToPath(new URL('../backend/src/BarberBooking.Web/wwwroot/app', import.meta.url))

const DEV_SERVER_PORT = 5173

export default defineConfig(({ command }) => ({
  plugins: [react()],

  // Built files live under /app/ on the ASP.NET Core site; the dev server serves from its own root.
  base: command === 'build' ? '/app/' : '/',

  server: {
    port: DEV_SERVER_PORT,
    strictPort: true, // the MVC app expects exactly this port (Vite:DevServerUrl)
    // The page comes from https://localhost:7066 and loads scripts from here: allow that origin.
    cors: { origin: [/^https?:\/\/localhost(:\d+)?$/] },
    // Absolute URLs for assets (fonts, images) referenced from CSS, so they load from the dev server
    // and not from the ASP.NET Core origin.
    origin: `http://localhost:${DEV_SERVER_PORT}`,
  },

  build: {
    outDir,
    emptyOutDir: true, // outDir is outside this folder, so Vite needs explicit permission to clear it
    // manifest.json: source entry -> hashed output files, read by the MVC <vite-entry> tag helper.
    // Not the default .vite/manifest.json: .NET leaves dot-folders out of publish.
    manifest: 'manifest.json',
    rolldownOptions: { input: entries }, // Vite 8 bundles with Rolldown (Rust successor of Rollup)
  },

  test: {
    environment: 'jsdom',
    // The page and the fake API share one origin, as in the real app (same-origin): XMLHttpRequest (uploads)
    // checks CORS in jsdom, fetch in Node does not.
    environmentOptions: { jsdom: { url: 'http://localhost/' } },
    include: ['src/**/*.test.{ts,tsx}'],
    // A whole typed-in flow (booking, quick add) is one test. On a busy machine it can take longer than the
    // default 5 s without anything being wrong; the limit is there to catch hangs, which 20 s still does.
    testTimeout: 20_000,
    restoreMocks: true,
    // MSW server, jest-dom matchers, cleanup between tests (see the file).
    setupFiles: ['src/test/setup.ts'],
  },
}))
