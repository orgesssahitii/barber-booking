import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { RescheduleRequest } from '../api/types'
import { API_BASE, appointment, TODAY, TOKEN } from '../test/fixtures'
import { renderWidget } from '../test/renderWidget'
import { recordRequests, server } from '../test/server'

// The manage page (/sq/rezervimi/{token}) against the fake API. The default booking is Tuesday
// 8 June 2027 10:00 with Arben, changeable until 08:00 that day; "now" is Monday 7 June 08:00.

const appointmentUrl = `${API_BASE}/appointments/:token`

function serveAppointment(overrides: Parameters<typeof appointment>[0]) {
  server.use(http.get(appointmentUrl, () => HttpResponse.json(appointment(overrides))))
}

describe('manage page', () => {
  it('shows the booking with the deadline, Change time and Cancel while changes are allowed', async () => {
    renderWidget({ mode: 'manage' })

    expect(await screen.findByRole('heading', { name: 'Përshëndetje, Besa Krasniqi!' })).toBeInTheDocument()
    expect(screen.getByText('Qethje')).toBeInTheDocument()
    expect(screen.getByText(/^Mund ta ndryshoni ose ta anuloni deri më .*08:00\.$/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ndrysho orën' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anulo rezervimin' })).toBeInTheDocument()
  })

  it('shows the deadline and the phone instead of Cancel when it is too late', async () => {
    serveAppointment({ canChange: false })
    renderWidget({ mode: 'manage' })

    await screen.findByRole('heading', { name: 'Përshëndetje, Besa Krasniqi!' })
    expect(screen.getByText(/^Ndryshimet online ishin të mundura deri më .*08:00\./)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Anulo rezervimin' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Ndrysho orën' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Na telefononi · +383 44 123 456' })).toHaveAttribute(
      'href',
      'tel:+38344123456',
    )
  })

  it('says the same in English', async () => {
    serveAppointment({ canChange: false })
    renderWidget({ mode: 'manage', language: 'en' })

    await screen.findByRole('heading', { name: 'Hello, Besa Krasniqi!' })
    expect(screen.getByText('Haircut')).toBeInTheDocument()
    expect(screen.getByText(/^Online changes were possible until .*08:00\. To change or cancel/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel booking' })).not.toBeInTheDocument()
  })

  it('cancels after the confirmation dialog', async () => {
    const cancels = recordRequests('POST', '/cancel')
    const { user } = renderWidget({ mode: 'manage' })

    await user.click(await screen.findByRole('button', { name: 'Anulo rezervimin' }))
    const dialog = screen.getByRole('dialog', { name: 'Ta anulojmë rezervimin?' })
    expect(dialog).toHaveAccessibleDescription(/^Qethje, .*10:00\. Ky veprim nuk mund të kthehet mbrapsht\.$/)
    expect(cancels).toHaveLength(0) // opening the dialog sends nothing

    await user.click(screen.getByRole('button', { name: 'Po, anuloje' }))

    const notice = await screen.findByText('Rezervimi u anulua. Shpresojmë t’ju shohim së shpejti!')
    expect(notice).toHaveFocus()
    expect(dialog).not.toHaveAttribute('open')
    expect(screen.getByText('Ky rezervim është anuluar.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Anulo rezervimin' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Rezervo një termin të ri' })).toHaveAttribute('href', '/sq/rezervo')
    expect(cancels).toHaveLength(1)
  })

  it('moves the booking, asking for times with the token so its own time counts as free', async () => {
    const slotRequests = recordRequests('GET', '/slots')
    const reschedules = recordRequests('POST', '/reschedule')
    const { user } = renderWidget({ mode: 'manage' })

    await user.click(await screen.findByRole('button', { name: 'Ndrysho orën' }))
    await screen.findByRole('heading', { name: 'Zgjidhni një orë të re' })
    // The current stylist is kept unless the customer switches to "anyone".
    expect(screen.getByRole('button', { name: 'Me Arben' })).toHaveAttribute('aria-pressed', 'true')

    await user.click(await screen.findByRole('button', { name: '14:00' }))
    await screen.findByRole('heading', { name: 'Konfirmoni orën e re' })
    await user.click(screen.getByRole('button', { name: 'Konfirmo orën e re' }))

    expect(await screen.findByText(/^Ora u ndryshua: .*14:00\.$/)).toHaveFocus()
    expect(window.location.search).toBe('') // back on the overview

    const first = new URL(slotRequests[0]?.url ?? '')
    expect(Object.fromEntries(first.searchParams)).toEqual({
      serviceId: '1',
      staffId: '1',
      date: TODAY,
      token: TOKEN,
    })
    const sent = (await reschedules[0]?.json()) as RescheduleRequest
    expect(sent).toEqual({ startLocal: `${TODAY}T14:00`, staffId: 1 })
  })

  it('says the booking was not found for an unknown link', async () => {
    server.use(
      http.get(appointmentUrl, () =>
        HttpResponse.json({ status: 404, title: 'Not found', code: 'booking.not_found' }, { status: 404 }),
      ),
    )
    renderWidget({ mode: 'manage' })

    expect(await screen.findByRole('heading', { name: 'Rezervimi nuk u gjet' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Rezervo një termin të ri' })).toHaveAttribute('href', '/sq/rezervo')
  })
})
