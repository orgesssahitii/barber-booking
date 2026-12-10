import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { QuickAddBody, UpdateAppointmentBody } from '../api/staffTypes'
import { appointment, ARBEN, DAY, DRITON, STAFF_API } from '../test/adminFixtures'
import { conflict, freeTimes, savedFrom } from '../test/adminServer'
import { renderAdmin } from '../test/renderAdmin'
import { recordRequests, server } from '../test/server'

// The calendar as staff use it: add a booking, answer the server's 409s, change a status, move a booking.
// Clock: Monday 7 June 2027 in Prishtina; Besnik's haircut with Arben is at 10:00.

const bodies = async <T,>(requests: Request[]) => Promise.all(requests.map(async (r) => (await r.json()) as T))

/** Opens the quick add drawer from Arben's column header and fills a new customer + 11:00. */
async function startQuickAdd() {
  const view = renderAdmin()
  await view.user.click(await screen.findByRole('button', { name: 'Rezervim i ri te Arben' }))
  const drawer = await screen.findByRole('dialog', { name: 'Rezervim i ri' })
  const form = within(drawer)
  await view.user.type(form.getByRole('combobox', { name: 'Telefoni ose emri' }), '044 555 666')
  await view.user.type(form.getByLabelText('Emri i klientit'), 'Valon Berisha')
  fireEvent.change(form.getByLabelText('Ora'), { target: { value: '11:00' } })
  return { ...view, drawer, form }
}

describe('quick add', () => {
  it('books a new customer with the column, date and service chosen for you', async () => {
    const sent = recordRequests('POST', '/api/staff/appointments')
    const { user, form, drawer } = await startQuickAdd()

    // Pre-filled from the clicked column: Arben, his first service, today.
    expect(form.getByLabelText('Stafi')).toHaveDisplayValue('Arben')
    expect(form.getByLabelText('Shërbimi')).toHaveDisplayValue(/Qethje/)
    expect(form.getByLabelText('Data')).toHaveValue(DAY)

    await user.click(form.getByRole('button', { name: /^Rezervo/ }))

    expect(await screen.findByText('U rezervua: Valon Berisha, E hënë, 7 qershor · 11:00')).toBeInTheDocument()
    // The drawer closes through a history step (Back), which lands after the toast: wait for it.
    await waitFor(() => { expect(drawer).not.toBeInTheDocument() })
    expect(await bodies<QuickAddBody>(sent)).toEqual([{
      customerPhone: '044 555 666',
      customerName: 'Valon Berisha',
      serviceId: 1,
      staffId: ARBEN,
      startLocal: `${DAY}T11:00`,
      source: 'Phone',
      notes: null,
      overrideWarnings: false,
    }])
  })

  it('shows its own errors before asking the server, and focuses the first one', async () => {
    const sent = recordRequests('POST', '/api/staff/appointments')
    const view = renderAdmin()
    await view.user.click(await screen.findByRole('button', { name: 'Rezervim i ri te Arben' }))
    const form = within(await screen.findByRole('dialog', { name: 'Rezervim i ri' }))
    await view.user.type(form.getByRole('combobox', { name: 'Telefoni ose emri' }), '12')

    await view.user.click(form.getByRole('button', { name: /^Rezervo/ }))

    const phone = form.getByRole('combobox', { name: 'Telefoni ose emri' })
    expect(phone).toHaveFocus()
    expect(phone).toHaveAccessibleDescription(/Numri nuk duket i saktë/)
    expect(form.getByLabelText(/^Emri i klientit/)).toHaveAccessibleDescription('Klient i ri: shkruani emrin.')
    expect(sent).toHaveLength(0)
  })

  it('books a walk-in without a phone number: only the name is needed', async () => {
    const sent = recordRequests('POST', '/api/staff/appointments')
    const view = renderAdmin()
    await view.user.click(await screen.findByRole('button', { name: 'Rezervim i ri te Arben' }))
    const drawer = await screen.findByRole('dialog', { name: 'Rezervim i ri' })
    const form = within(drawer)
    fireEvent.change(form.getByLabelText('Ora'), { target: { value: '11:00' } })

    // A phone call needs the number...
    await view.user.click(form.getByRole('button', { name: /^Rezervo/ }))
    const phone = form.getByRole('combobox', { name: 'Telefoni ose emri' })
    expect(phone).toHaveAccessibleDescription(/Shkruani numrin e telefonit/)
    expect(sent).toHaveLength(0)

    // ...someone at the desk does not.
    await view.user.click(form.getByRole('radio', { name: 'Në sallon' }))
    expect(phone).toHaveAccessibleDescription(/numri nuk është i detyrueshëm/)
    await view.user.type(form.getByLabelText(/^Emri i klientit/), 'Klient pa numër')
    await view.user.click(form.getByRole('button', { name: /^Rezervo/ }))

    expect(await screen.findByText(/^U rezervua: Klient pa numër/)).toBeInTheDocument()
    await waitFor(() => { expect(drawer).not.toBeInTheDocument() })
    expect(await bodies<QuickAddBody>(sent)).toEqual([expect.objectContaining({
      customerPhone: null,
      customerName: 'Klient pa numër',
      source: 'WalkIn',
    })])
  })

  it('asks before breaking a soft rule, then books with overrideWarnings', async () => {
    const sent = recordRequests('POST', '/api/staff/appointments')
    server.use(http.post(`${STAFF_API}/appointments`, async ({ request }) => {
      const body = (await request.json()) as QuickAddBody
      return body.overrideWarnings
        ? HttpResponse.json(savedFrom(body), { status: 201 })
        : conflict('booking.needs_confirmation', { warnings: ['outside_hours'] })
    }))
    const { user, form } = await startQuickAdd()

    await user.click(form.getByRole('button', { name: /^Rezervo/ }))

    const alert = await form.findByRole('alert')
    expect(alert).toHaveTextContent('jashtë orarit të punës ose të sallonit')
    expect(alert).toHaveFocus()
    await user.click(within(alert).getByRole('button', { name: 'Rezervo gjithsesi' }))

    expect(await screen.findByText(/^U rezervua: Valon Berisha/)).toBeInTheDocument()
    expect((await bodies<QuickAddBody>(sent)).map((b) => b.overrideWarnings)).toEqual([false, true])
  })

  it('offers the free times when the slot is taken, and books the one picked', async () => {
    const sent = recordRequests('POST', '/api/staff/appointments')
    server.use(http.post(`${STAFF_API}/appointments`, async ({ request }) => {
      const body = (await request.json()) as QuickAddBody
      return body.startLocal.endsWith('11:00')
        ? conflict('booking.slot_taken', { conflicts: ['overlaps_appointment'], availableSlots: freeTimes(ARBEN, ['11:30', '12:00']) })
        : HttpResponse.json(savedFrom(body), { status: 201 })
    }))
    const { user, form } = await startQuickAdd()

    await user.click(form.getByRole('button', { name: /^Rezervo/ }))

    const alert = await form.findByRole('alert')
    expect(alert).toHaveTextContent('Kjo kohë mbivendoset me një termin tjetër.')
    // No "book anyway" for an overlap: the server never allows a double booking.
    expect(within(alert).queryByRole('button', { name: 'Rezervo gjithsesi' })).not.toBeInTheDocument()
    await user.click(within(alert).getByRole('button', { name: '11:30' }))
    expect(form.getByLabelText('Ora')).toHaveValue('11:30')
    expect(form.queryByRole('alert')).not.toBeInTheDocument()

    await user.click(form.getByRole('button', { name: /^Rezervo/ }))

    expect(await screen.findByText('U rezervua: Valon Berisha, E hënë, 7 qershor · 11:30')).toBeInTheDocument()
    expect((await bodies<QuickAddBody>(sent)).map((b) => b.startLocal)).toEqual([`${DAY}T11:00`, `${DAY}T11:30`])
  })
})

describe('appointment status', () => {
  it('allows Done and No-show only once the appointment has started', async () => {
    renderAdmin({ path: `/day/${DAY}?appointment=41`, time: '08:00' })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))
    await panel.findByText('Besnik Krasniqi')

    expect(panel.getByRole('button', { name: 'Kryer' })).toBeDisabled()
    expect(panel.getByRole('button', { name: 'Nuk erdhi' })).toBeDisabled()
    expect(panel.getByText(/mund të zgjidhen kur termini ka filluar/)).toBeInTheDocument()
  })

  it('marks it done with the rowVersion it was loaded with', async () => {
    const sent = recordRequests('PATCH', '/api/staff/appointments/41')
    const { user } = renderAdmin({ path: `/day/${DAY}?appointment=41`, time: '10:15' })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))

    await user.click(await panel.findByRole('button', { name: 'Kryer' }))

    expect(await panel.findByRole('status')).toHaveTextContent('Statusi: Kryer.')
    expect(panel.getByRole('button', { name: 'Ktheje në rezervuar' })).toBeInTheDocument()
    expect(await bodies<UpdateAppointmentBody>(sent)).toEqual([{ rowVersion: 'AAAAAAAAB9E=', status: 'Completed' }])
  })

  it('asks before cancelling; "keep" sends nothing', async () => {
    const sent = recordRequests('PATCH', '/api/staff/appointments/41')
    const { user } = renderAdmin({ path: `/day/${DAY}?appointment=41` })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))

    await user.click(await panel.findByRole('button', { name: 'Anulo terminin' }))
    expect(panel.getByRole('button', { name: 'Jo, mbaje' })).toHaveFocus()
    await user.click(panel.getByRole('button', { name: 'Jo, mbaje' }))
    expect(sent).toHaveLength(0)

    await user.click(panel.getByRole('button', { name: 'Anulo terminin' }))
    await user.click(panel.getByRole('button', { name: 'Po, anuloje' }))

    expect(await panel.findByRole('status')).toHaveTextContent('Statusi: Anuluar.')
    expect((await bodies<UpdateAppointmentBody>(sent))[0]).toMatchObject({ status: 'Cancelled' })
  })

  it('reloads the appointment when someone else changed it first', async () => {
    const reloads = recordRequests('GET', '/api/staff/appointments/41')
    server.use(http.patch(`${STAFF_API}/appointments/41`, () => conflict('appointment.changed_concurrently')))
    const { user } = renderAdmin({ path: `/day/${DAY}?appointment=41`, time: '10:15' })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))

    await user.click(await panel.findByRole('button', { name: 'Kryer' }))

    expect(await panel.findByRole('alert')).toHaveTextContent('Dikush tjetër e ndryshoi këtë termin sapo.')
    await waitFor(() => { expect(reloads).toHaveLength(2) }) // first load + reload with the new rowVersion
  })
})

describe('moving an appointment', () => {
  it('moves to another staff member, picking a free time after a 409', async () => {
    const sent = recordRequests('PATCH', '/api/staff/appointments/41')
    server.use(http.patch(`${STAFF_API}/appointments/41`, async ({ request }) => {
      const body = (await request.json()) as UpdateAppointmentBody
      if ('startLocal' in body && body.startLocal.endsWith('15:00')) {
        return conflict('booking.slot_taken', { conflicts: ['overlaps_appointment'], availableSlots: freeTimes(DRITON, ['15:30', '16:00']) })
      }
      if (!('startLocal' in body)) return HttpResponse.json(appointment())
      return HttpResponse.json(appointment({ staffId: body.staffId, staffName: 'Driton', startLocal: `${body.startLocal}:00+02:00` }))
    }))
    const { user } = renderAdmin({ path: `/day/${DAY}?appointment=41` })
    const panel = within(await screen.findByRole('dialog', { name: 'Termini' }))

    await user.click(await panel.findByRole('button', { name: 'Ndrysho kohën ose stafin' }))
    await user.selectOptions(panel.getByRole('combobox', { name: 'Stafi' }), 'Driton')
    fireEvent.change(panel.getByLabelText('Ora'), { target: { value: '15:00' } })
    await user.click(panel.getByRole('button', { name: 'Ruaj ndryshimin' }))

    const alert = await panel.findByRole('alert')
    await user.click(within(alert).getByRole('button', { name: '15:30' })) // Driton's free times, not Arben's
    await user.click(panel.getByRole('button', { name: 'Ruaj ndryshimin' }))

    expect(await panel.findByText('U zhvendos: E hënë, 7 qershor · 15:30, Driton.')).toHaveAttribute('role', 'status')
    expect(await bodies<UpdateAppointmentBody>(sent)).toEqual([
      { rowVersion: 'AAAAAAAAB9E=', staffId: DRITON, startLocal: `${DAY}T15:00`, overrideWarnings: false },
      { rowVersion: 'AAAAAAAAB9E=', staffId: DRITON, startLocal: `${DAY}T15:30`, overrideWarnings: false },
    ])
  })
})

describe('walk-ins without a phone', () => {
  it('show "no phone number" in the panel instead of a call link', async () => {
    const walkIn = appointment({ customerName: 'Klient pa numër', customerPhone: null, source: 'WalkIn' })
    server.use(
      http.get(`${STAFF_API}/appointments`, () => HttpResponse.json([walkIn])),
      http.get(`${STAFF_API}/appointments/:id`, () => HttpResponse.json(walkIn)))
    renderAdmin({ path: `/day/${DAY}?appointment=41` })

    const panel = await screen.findByRole('region', { name: 'Klienti' })
    expect(await within(panel).findByText('Pa numër telefoni')).toBeInTheDocument()
    expect(within(panel).queryByRole('link')).not.toBeInTheDocument()
  })
})

describe('top bar', () => {
  it('shows the logo (icon on phones) linking back to the calendar, also from the settings', async () => {
    const { user, container } = renderAdmin({ path: '/settings/services' })

    const home = await screen.findByRole('link', { name: 'Olluri Hair' })
    const logo = within(home).getByRole('img', { name: 'Olluri Hair' })
    expect(logo).toHaveAttribute('src', '/images/brand/logo-wordmark.png')
    expect(logo).toHaveAttribute('width', '507')
    expect(logo).toHaveAttribute('height', '114')
    const phone = container.querySelector('picture source')
    expect(phone).toHaveAttribute('srcset', '/images/brand/logo-mark.png')
    expect(phone).toHaveAttribute('media', '(max-width: 599px)')

    await user.click(home)
    expect(await screen.findByRole('heading', { name: /7 qershor/ })).toBeInTheDocument()
  })
})
