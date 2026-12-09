import { screen, within } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { CreateAppointmentRequest } from '../api/types'
import { API_BASE, SLUG, slotsResult, TODAY } from '../test/fixtures'
import { renderWidget } from '../test/renderWidget'
import { recordRequests, server } from '../test/server'

// Component tests: the whole widget in a simulated browser (jsdom), driven like a person would drive
// it (user-event clicks and typing), against a fake API (MSW). Elements are found by role and
// accessible name, the way screen readers find them, so these tests also check the accessibility wiring.

const appointmentsUrl = `${API_BASE}/${SLUG}/appointments`

/** Department -> service -> anyone -> today 10:00: ends on the details form. */
async function chooseHaircutAt10(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: /Meshkuj/ }))
  await user.click(await screen.findByRole('button', { name: /Qethje/ }))
  await user.click(await screen.findByRole('button', { name: /Kushdo që është i lirë/ }))
  await user.click(await screen.findByRole('button', { name: '10:00' }))
  await screen.findByRole('heading', { name: 'Të dhënat tuaja' })
}

async function fillDetails(user: UserEvent) {
  await user.type(screen.getByLabelText('Emri dhe mbiemri'), 'Besa Krasniqi')
  await user.type(screen.getByLabelText('Numri i telefonit'), '044 123 456')
  await user.click(screen.getByRole('button', { name: 'Vazhdo' }))
  await screen.findByRole('heading', { name: 'Kontrolloni dhe konfirmoni' })
}

async function bodies(requests: Request[]) {
  return Promise.all(requests.map((r) => r.json() as Promise<CreateAppointmentRequest>))
}

describe('booking widget', () => {
  it('books from the first step to the confirmation', async () => {
    const posts = recordRequests('POST', '/appointments')
    const { user } = renderWidget()

    expect(await screen.findByRole('heading', { name: 'Zgjidhni repartin' })).toBeInTheDocument()
    await chooseHaircutAt10(user)
    await fillDetails(user)

    // The summary lists the choices and the details before anything is sent.
    expect(screen.getByText('Stilisti i parë i lirë')).toBeInTheDocument()
    expect(screen.getByText('Besa Krasniqi')).toBeInTheDocument()
    expect(posts).toHaveLength(0)

    await user.click(screen.getByRole('button', { name: 'Konfirmo rezervimin' }))

    const heading = await screen.findByRole('heading', { name: 'Rezervimi u konfirmua' })
    expect(heading).toHaveFocus() // keyboard and screen reader users land on the result
    expect(screen.getByText('Faleminderit, Besa Krasniqi! Ju presim.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Menaxho rezervimin' })).toHaveAttribute('href', '/sq/rezervimi/new-token')
    // The choices are cleared from the URL: a refresh starts a new booking.
    expect(window.location.search).toBe('')

    const [sent] = await bodies(posts)
    expect(sent).toEqual({
      serviceId: 1,
      staffId: null, // "anyone available"
      startLocal: `${TODAY}T10:00`, // shop wall-clock time, never converted in the browser
      customerName: 'Besa Krasniqi',
      customerPhone: '044 123 456',
      customerEmail: null,
      notes: null,
      language: 'sq', // the page's language: the confirmation email is written in it
      website: '',
    })
  })

  it('shows the fresh free times after a 409 and books the one picked from them', async () => {
    // The first booking attempt loses the race; the answer carries the day's current free times.
    server.use(
      http.post(
        appointmentsUrl,
        () =>
          HttpResponse.json(
            {
              status: 409,
              title: 'The time slot is no longer available.',
              code: 'booking.slot_taken',
              availableSlots: slotsResult(TODAY, ['10:30', '14:00']),
            },
            { status: 409 },
          ),
        { once: true },
      ),
    )
    const posts = recordRequests('POST', '/appointments')
    const { user } = renderWidget()

    await chooseHaircutAt10(user)
    await fillDetails(user)
    await user.click(screen.getByRole('button', { name: 'Konfirmo rezervimin' }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveFocus()
    expect(alert).toHaveTextContent('Dikush sapo e rezervoi këtë orë')
    // Only the times from the 409 answer are offered (10:00 is gone).
    expect(within(alert).queryByRole('button', { name: '10:00' })).not.toBeInTheDocument()
    await user.click(within(alert).getByRole('button', { name: '14:00' }))

    // Back to a normal summary with the new time, focus on the Confirm button.
    const confirm = screen.getByRole('button', { name: 'Konfirmo rezervimin' })
    expect(confirm).toHaveFocus()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByText(/· 14:00$/)).toBeInTheDocument()
    expect(new URLSearchParams(window.location.search).get('time')).toBe('14:00')

    await user.click(confirm)
    await screen.findByRole('heading', { name: 'Rezervimi u konfirmua' })
    expect((await bodies(posts)).map((b) => b.startLocal)).toEqual([`${TODAY}T10:00`, `${TODAY}T14:00`])
  })

  it('puts validation errors on the right fields and focuses the first one', async () => {
    const { user } = renderWidget()
    await chooseHaircutAt10(user)

    await user.click(screen.getByRole('button', { name: 'Vazhdo' }))

    const name = screen.getByLabelText('Emri dhe mbiemri')
    const phone = screen.getByLabelText('Numri i telefonit')
    const email = screen.getByLabelText('Email (opsional)')
    // aria-invalid + aria-describedby: a screen reader reads the message together with the field.
    expect(name).toHaveAttribute('aria-invalid', 'true')
    expect(name).toHaveAccessibleDescription('Ju lutemi shkruani emrin tuaj.')
    expect(phone).toHaveAttribute('aria-invalid', 'true')
    expect(phone).toHaveAccessibleDescription(/^Ju lutemi shkruani numrin e telefonit\./)
    expect(email).toHaveAttribute('aria-invalid', 'false')
    expect(name).toHaveFocus()
    expect(screen.getByText('Ju lutemi korrigjoni 2 fusha.')).toBeInTheDocument()

    // After the first attempt the messages follow the typing.
    await user.type(name, 'Besa')
    await user.type(phone, '123')
    await user.type(email, 'besa@')
    expect(name).toHaveAttribute('aria-invalid', 'false')
    expect(phone).toHaveAccessibleDescription(/^Numri nuk duket i saktë/)
    expect(email).toHaveAccessibleDescription(/^Email-i nuk duket i saktë/)

    await user.click(screen.getByRole('button', { name: 'Vazhdo' }))
    expect(phone).toHaveFocus() // the first field still wrong
    expect(screen.getByRole('heading', { name: 'Të dhënat tuaja' })).toBeInTheDocument()
  })

  it('sends the form back with the error on the field the server rejected', async () => {
    server.use(
      http.post(appointmentsUrl, () =>
        HttpResponse.json(
          { status: 400, title: 'Validation failed', errors: { customerPhone: ['Phone number is not valid.'] } },
          { status: 400 },
        ),
      ),
    )
    const { user } = renderWidget()
    await chooseHaircutAt10(user)
    await fillDetails(user)
    await user.click(screen.getByRole('button', { name: 'Konfirmo rezervimin' }))

    await screen.findByRole('heading', { name: 'Të dhënat tuaja' })
    const phone = screen.getByLabelText('Numri i telefonit')
    expect(phone).toHaveAttribute('aria-invalid', 'true')
    expect(phone).toHaveAccessibleDescription(/^Numri nuk duket i saktë/) // our Albanian text, not the server's English
    expect(screen.getByLabelText('Emri dhe mbiemri')).toHaveAttribute('aria-invalid', 'false')
    expect(phone).toHaveValue('044 123 456') // nothing typed is lost

    // Typing in that field clears the server's complaint.
    await user.type(phone, '7')
    expect(phone).toHaveAttribute('aria-invalid', 'false')
  })

  it('keeps the honeypot hidden from people and sends it empty', async () => {
    const posts = recordRequests('POST', '/appointments')
    const { user, container } = renderWidget()
    await chooseHaircutAt10(user)

    // Not reachable for people: outside the accessibility tree and out of the Tab order.
    expect(screen.queryByRole('textbox', { name: 'Lëreni bosh këtë fushë' })).not.toBeInTheDocument()
    const honeypot = container.querySelector<HTMLInputElement>('input[name="website"]')
    expect(honeypot).toHaveAttribute('tabindex', '-1')
    expect(honeypot?.closest('[aria-hidden="true"]')).not.toBeNull()

    // Tabbing through the whole form never lands on it.
    screen.getByLabelText('Emri dhe mbiemri').focus()
    for (let i = 0; i < 6; i++) {
      await user.tab()
      expect(document.activeElement).not.toBe(honeypot)
    }

    await fillDetails(user)
    await user.click(screen.getByRole('button', { name: 'Konfirmo rezervimin' }))
    await screen.findByRole('heading', { name: 'Rezervimi u konfirmua' })
    expect((await bodies(posts))[0]?.website).toBe('')
  })
})

describe('booking widget in English', () => {
  it('shows English texts and English names, falling back to Albanian ones', async () => {
    const { user } = renderWidget({ language: 'en' })

    await screen.findByRole('heading', { name: 'Choose a department' })
    await user.click(screen.getByRole('button', { name: /^Men/ }))
    await screen.findByRole('heading', { name: 'Choose a service' })
    expect(screen.getByRole('button', { name: /Haircut/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Rregullim mjekre/ })).toBeInTheDocument() // no English name in the data

    await user.click(screen.getByRole('button', { name: /Haircut/ }))
    await user.click(await screen.findByRole('button', { name: /Anyone available/ }))
    await screen.findByRole('heading', { name: 'Choose a date and time' })
    expect(await screen.findByRole('group', { name: 'Morning' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Afternoon' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Date' })).toBeInTheDocument()
  })

  it('keeps the place when the language switch carries the query string over', async () => {
    // The layout's language link is the other language's page + the same query string.
    const { user } = renderWidget({
      language: 'en',
      url: `/en/book?department=1&service=1&staff=any&date=${TODAY}&time=10:00`,
    })

    await screen.findByRole('heading', { name: 'Your details' })
    expect(screen.getByText(/10:00$/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Continue' }))
    expect(screen.getByLabelText('Full name')).toHaveAccessibleDescription('Please enter your name.')
  })
})
