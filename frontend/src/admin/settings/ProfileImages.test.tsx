import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { ShopImages } from '../../api/settingsTypes'
import { STAFF_API, uploadedImage } from '../../test/adminFixtures'
import { renderAdmin } from '../../test/renderAdmin'
import { recordRequests, server } from '../../test/server'
import { recordUploads } from '../../test/uploads'

// Logo / icon / home-page photo on the Profile page: upload with progress, preview, use, discard, remove.

const png = (name = 'logo.png', type = 'image/png') => new File([new Uint8Array([137, 80, 78, 71, 1, 2, 3])], name, { type })
const none: ShopImages = { logo: null, logoMark: null, hero: null }

/** Answers every upload with image 77; returns the forms the page sent (read before sending, see recordUploads). */
function acceptUploads() {
  const sent = recordUploads()
  // The handler does not read the multipart body: it answers right away.
  server.use(http.post(`${STAFF_API}/settings/images`, () => HttpResponse.json(uploadedImage(77, 'Logo'), { status: 201 })))
  return sent
}

const logoCard = async () => screen.findByRole('article', { name: 'Logoja' })

describe('profile images', () => {
  it('shows the default logo on the dark header colour with the reminder', async () => {
    renderAdmin({ path: '/settings/profile' })
    const card = await logoCard()
    expect(within(card).getByText(/Shfaqet mbi sfond të errët/)).toBeInTheDocument()
    expect(within(card).getByText('Logoja e paracaktuar')).toBeInTheDocument()
    const preview = within(card).getByRole('img', { name: 'Pamje paraprake: Olluri Hair' })
    expect(preview).toHaveAttribute('src', '/images/brand/logo-wordmark.png')
    expect(preview.parentElement).toHaveClass('adm-logo-preview')
    expect(within(card).queryByRole('button', { name: 'Fshije' })).not.toBeInTheDocument()
  })

  it('uploads a logo, previews it and uses it only after "Use this"', async () => {
    const sent = acceptUploads()
    const used = recordRequests('PUT', '/settings/profile/images/logo')
    server.use(http.put(`${STAFF_API}/settings/profile/images/logo`, () => HttpResponse.json({ ...none, logo: uploadedImage(77) })))
    const { user } = renderAdmin({ path: '/settings/profile' })
    const card = await logoCard()

    await user.upload(within(card).getByLabelText('Zgjidhni një foto'), png())

    expect(await within(card).findByText('E re (ende pa u përdorur)')).toBeInTheDocument()
    expect(sent().map((u) => [u.fields.purpose, u.fileName])).toEqual([['Logo', 'logo.png']])
    expect(used).toHaveLength(0)                                   // nothing changes on the site yet
    const useButton = within(card).getByRole('button', { name: 'Përdore këtë' })
    expect(useButton).toHaveFocus()

    await user.click(useButton)

    expect(await screen.findByText(/U ruajt\./)).toBeInTheDocument()
    expect(await Promise.all(used.map(async (r) => (await r.json()) as unknown))).toEqual([{ imageId: 77 }])
    expect(within(card).getByRole('img')).toHaveAttribute('src', uploadedImage(77).variants[0]?.url)
    expect(within(card).getByRole('button', { name: 'Fshije' })).toBeInTheDocument()
  })

  it('refuses an SVG in the browser without uploading it', async () => {
    const uploads = recordRequests('POST', '/settings/images')
    renderAdmin({ path: '/settings/profile' })
    const card = await logoCard()

    // The file dialog's "All files" lets anything through: the accept list is only a hint.
    const anyFile = userEvent.setup({ applyAccept: false })
    await anyFile.upload(within(card).getByLabelText('Zgjidhni një foto'), png('logo.svg', 'image/svg+xml'))

    expect(await within(card).findByRole('alert')).toHaveTextContent('Vetëm foto JPEG, PNG ose WebP')
    expect(uploads).toHaveLength(0)
  })

  it("shows the server's answer when it refuses the content", async () => {
    server.use(http.post(`${STAFF_API}/settings/images`, () =>
      HttpResponse.json({ status: 400, code: 'image.unsupported_type' }, { status: 400 })))
    const { user } = renderAdmin({ path: '/settings/profile' })
    const card = await logoCard()

    await user.upload(within(card).getByLabelText('Zgjidhni një foto'), png('renamed.png'))

    expect(await within(card).findByRole('alert')).toHaveTextContent('Vetëm foto JPEG, PNG ose WebP')
  })

  it('discards an upload the owner does not want', async () => {
    acceptUploads()
    const discarded = recordRequests('DELETE', '/settings/images/77')
    server.use(http.delete(`${STAFF_API}/settings/images/77`, () => new HttpResponse(null, { status: 204 })))
    const { user } = renderAdmin({ path: '/settings/profile' })
    const card = await logoCard()

    await user.upload(within(card).getByLabelText('Zgjidhni një foto'), png())
    await user.click(await within(card).findByRole('button', { name: 'Hiqe' }))

    await waitFor(() => { expect(discarded).toHaveLength(1) })
    expect(within(card).queryByText('E re (ende pa u përdorur)')).not.toBeInTheDocument()
  })

  it('removes the hero photo after a confirmation', async () => {
    server.use(http.get(`${STAFF_API}/settings/profile/images`, () => HttpResponse.json({ ...none, hero: uploadedImage(5, 'Hero') })))
    const removed = recordRequests('DELETE', '/settings/profile/images/hero')
    server.use(http.delete(`${STAFF_API}/settings/profile/images/hero`, () => HttpResponse.json(none)))
    const { user } = renderAdmin({ path: '/settings/profile' })
    const card = await screen.findByRole('article', { name: 'Foto e ballinës' })

    await user.click(await within(card).findByRole('button', { name: 'Fshije' }))
    expect(within(card).getByText('Ta fshijmë? Faqja kthehet te sfondi i paracaktuar.')).toBeInTheDocument()
    await user.click(within(card).getByRole('button', { name: 'Po, fshije' }))

    expect(await within(card).findByText('Pa foto: shfaqet sfondi i paracaktuar.')).toBeInTheDocument()
    expect(removed).toHaveLength(1)
  })
})
