import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { InvitationLink, SaveServiceBody, SaveStaffBody, SettingsStaff, UpdateShopSettingsBody } from '../../api/settingsTypes'
import { appointment, ARBEN, DAY, DRITON, settingsStaff, STAFF_API } from '../../test/adminFixtures'
import { renderAdmin } from '../../test/renderAdmin'
import { recordRequests, server } from '../../test/server'

// The owner's settings (validation in the browser, what is sent) and what each role may see.

const bodies = async <T,>(requests: Request[]) => Promise.all(requests.map(async (r) => (await r.json()) as T))

describe('shop settings', () => {
  it('lets the owner ask for an email about every new online booking', async () => {
    const sent = recordRequests('PUT', '/api/staff/settings')
    const { user } = renderAdmin({ path: '/settings/shop' })
    const box = await screen.findByRole('checkbox', { name: 'Më dërgo email për çdo rezervim të ri online' })
    expect(box).not.toBeChecked()   // off unless the owner turns it on
    expect(box).toHaveAccessibleDescription(/Vetëm për ju/)

    await user.click(box)
    await user.click(screen.getByRole('button', { name: 'Ruaj' }))

    expect(await screen.findByText('U ruajt.')).toBeInTheDocument()
    const [body] = await bodies<UpdateShopSettingsBody>(sent)
    expect(body).toMatchObject({ notifyMeOfOnlineBookings: true, reminderHours: 24 })
  })
})

describe('service settings', () => {
  it('checks the fields in the browser first and sends nothing until they are right', async () => {
    const sent = recordRequests('PUT', '/api/staff/settings/services/1')
    const { user } = renderAdmin({ path: '/settings/services?edit=1' })
    const drawer = within(await screen.findByRole('dialog', { name: 'Ndrysho Qethje' }))
    const duration = drawer.getByRole('spinbutton', { name: /^Kohëzgjatja/ })
    const price = drawer.getByRole('textbox', { name: /^Çmimi/ })

    await user.clear(duration)
    await user.type(duration, '7')
    await user.clear(price)
    await user.type(price, '8,555')
    await user.click(drawer.getByRole('button', { name: 'Ruaj' }))

    expect(duration).toHaveFocus() // the first wrong field
    expect(duration).toHaveAccessibleDescription('Në hapa prej 5 minutash.')
    expect(price).toHaveAccessibleDescription(/^Çmim si 8 ose 8,50/)
    expect(sent).toHaveLength(0)

    // Fixing a field clears its message at once; a decimal comma is fine.
    await user.clear(duration)
    await user.type(duration, '35')
    expect(duration).not.toHaveAccessibleDescription('Në hapa prej 5 minutash.')
    await user.clear(price)
    await user.type(price, '9,50')
    await user.click(drawer.getByRole('button', { name: 'Ruaj' }))

    expect(await screen.findByText('U ruajt.')).toBeInTheDocument()
    // The drawer closes through a history step (Back), which lands after the notice: wait for it.
    await waitFor(() => { expect(screen.queryByRole('dialog', { name: 'Ndrysho Qethje' })).not.toBeInTheDocument() })
    expect(await bodies<SaveServiceBody>(sent)).toEqual([expect.objectContaining({
      departmentId: 1, name: 'Qethje', durationMinutes: 35, price: 9.5, staffIds: [ARBEN, DRITON],
    })])
  })

  it('shows a server field error next to its field', async () => {
    server.use(http.put(`${STAFF_API}/settings/services/1`, () => HttpResponse.json({
      status: 400, title: 'Validation', code: 'validation', errors: { name: ['Taken'] },
    }, { status: 400 })))
    const { user } = renderAdmin({ path: '/settings/services?edit=1' })
    const drawer = within(await screen.findByRole('dialog', { name: 'Ndrysho Qethje' }))

    await user.click(drawer.getByRole('button', { name: 'Ruaj' }))

    const name = drawer.getByRole('textbox', { name: /^Emri \(shqip\)/ })
    expect(await drawer.findByText('Serveri nuk e pranoi këtë vlerë.')).toBeInTheDocument()
    expect(name).toHaveAttribute('aria-invalid', 'true')
    expect(name).toHaveFocus()
  })
})

describe('staff settings', () => {
  it('refuses a shift that ends before it starts', async () => {
    const sent = recordRequests('PUT', '/api/staff/settings/staff/2')
    const { user } = renderAdmin({ path: `/settings/staff?edit=${String(DRITON)}` })
    const drawer = within(await screen.findByRole('dialog', { name: 'Ndrysho Driton' }))

    fireEvent.change(drawer.getByLabelText('Deri (E hënë)'), { target: { value: '11:00' } })
    await user.click(drawer.getByRole('button', { name: 'Ruaj' }))

    expect(await drawer.findByText('Mbarimi duhet të jetë pas fillimit.')).toBeInTheDocument()
    expect(sent).toHaveLength(0)
  })

  it('saves a split shift', async () => {
    const sent = recordRequests('PUT', '/api/staff/settings/staff/2')
    server.use(http.put(`${STAFF_API}/settings/staff/:id`, async ({ request }) =>
      HttpResponse.json({ ...settingsStaff[1], ...((await request.json()) as SaveStaffBody) })))
    const { user } = renderAdmin({ path: `/settings/staff?edit=${String(DRITON)}` })
    const drawer = within(await screen.findByRole('dialog', { name: 'Ndrysho Driton' }))

    fireEvent.change(drawer.getByLabelText('Deri (E hënë)'), { target: { value: '15:00' } })
    await user.click(drawer.getByRole('button', { name: /^\+ Shto orar\s*\(E hënë\)$/ }))
    const froms = drawer.getAllByLabelText('Nga (E hënë)')
    const tos = drawer.getAllByLabelText('Deri (E hënë)')
    fireEvent.change(froms[1] as HTMLElement, { target: { value: '16:00' } })
    fireEvent.change(tos[1] as HTMLElement, { target: { value: '20:00' } })
    await user.click(drawer.getByRole('button', { name: 'Ruaj' }))

    expect(await screen.findByText('U ruajt.')).toBeInTheDocument()
    const [body] = await bodies<SaveStaffBody>(sent)
    expect(body?.workingHours.filter((h) => h.dayOfWeek === 'Monday')).toEqual([
      { dayOfWeek: 'Monday', startTime: '12:00:00', endTime: '15:00:00' },
      { dayOfWeek: 'Monday', startTime: '16:00:00', endTime: '20:00:00' },
    ])
  })

  it('creates a set-password link and shows it once, ready to copy', async () => {
    const sent = recordRequests('POST', '/api/staff/settings/staff/2/invitation')
    server.use(http.post(`${STAFF_API}/settings/staff/:id/invitation`, () => HttpResponse.json<InvitationLink>({
      url: 'https://localhost/sq/ftesa?token=secret-token',
      expiresUtc: '2027-06-09T06:00:00Z',
      staff: { ...(settingsStaff[1] as SettingsStaff), login: { status: 'Invited', email: 'driton@example.test', invitationExpiresUtc: '2027-06-09T06:00:00Z' } },
    }, { status: 201 })))
    const { user } = renderAdmin({ path: `/settings/staff?edit=${String(DRITON)}` })
    const drawer = within(await screen.findByRole('dialog', { name: 'Ndrysho Driton' }))
    const email = drawer.getByRole('textbox', { name: /^Emaili për hyrje/ })

    await user.type(email, 'driton@')
    await user.click(drawer.getByRole('button', { name: 'Krijo lidhjen' }))
    expect(email).toHaveFocus()
    expect(email).toHaveAccessibleDescription('Shkruani një email të vlefshëm.')
    expect(sent).toHaveLength(0)

    await user.type(email, 'example.test')
    await user.click(drawer.getByRole('button', { name: 'Krijo lidhjen' }))

    const link = await drawer.findByRole('textbox', { name: /^Lidhja/ })
    expect(link).toHaveValue('https://localhost/sq/ftesa?token=secret-token')
    expect(link).toHaveFocus()
    expect(drawer.getByRole('button', { name: 'Kopjo' })).toBeInTheDocument()
    expect(await bodies(sent)).toEqual([{ email: 'driton@example.test', language: 'sq' }])
  })
})

describe('what each role sees', () => {
  it('the owner gets the settings link in the account menu', async () => {
    const { user } = renderAdmin()
    await user.click(await screen.findByLabelText('Llogaria'))

    await user.click(screen.getByRole('link', { name: 'Cilësimet' }))

    expect(await screen.findByRole('heading', { name: 'Shërbimet dhe çmimet' })).toBeInTheDocument()
  })

  it('staff get no settings link, an owner-only note and no settings requests', async () => {
    const requested = recordRequests('GET', '/api/staff/settings')
    const { user, unmount } = renderAdmin({ role: 'Staff' })
    await user.click(await screen.findByLabelText('Llogaria'))
    // The menu is open (its logout button shows), so a missing link really means "not offered".
    expect(await screen.findByRole('button', { name: 'Dil' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Cilësimet' })).not.toBeInTheDocument()
    unmount()

    renderAdmin({ role: 'Staff', path: '/settings/services' })

    expect(await screen.findByText('Vetëm pronari i sallonit mund të ndryshojë cilësimet.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(requested).toHaveLength(0)
  })

  it('staff start on their own column', async () => {
    renderAdmin({ role: 'Staff' })

    expect(await screen.findByRole('button', { name: 'Rezervim i ri te Driton' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rezervim i ri te Arben' })).not.toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Stafi' })).toHaveDisplayValue(/Vetëm unë/)
  })

  it("staff see someone else's appointment without the actions", async () => {
    server.use(http.get(`${STAFF_API}/appointments/41`, () => HttpResponse.json(appointment({ canEdit: false }))))
    renderAdmin({ role: 'Staff', path: `/day/${DAY}?appointment=41`, time: '10:15' })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))

    expect(await panel.findByText(/vetëm Arben, recepsioni ose pronari mund ta ndryshojnë/)).toBeInTheDocument()
    expect(panel.queryByRole('button', { name: 'Kryer' })).not.toBeInTheDocument()
    expect(panel.queryByRole('button', { name: 'Anulo terminin' })).not.toBeInTheDocument()
  })
})
