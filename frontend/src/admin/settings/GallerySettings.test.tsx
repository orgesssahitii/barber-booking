import { screen, waitFor, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { GalleryItem } from '../../api/settingsTypes'
import { galleryItem, STAFF_API } from '../../test/adminFixtures'
import { renderAdmin } from '../../test/renderAdmin'
import { recordRequests, server } from '../../test/server'
import { recordUploads } from '../../test/uploads'

// The owner's gallery: permission before upload, upload progress, reorder (buttons), edit, delete.

const jpeg = (name: string) => new File([new Uint8Array([0xff, 0xd8, 0xff, 1, 2])], name, { type: 'image/jpeg' })

function galleryOf(items: GalleryItem[]) {
  server.use(http.get(`${STAFF_API}/settings/gallery`, () => HttpResponse.json(items)))
}

describe('gallery settings', () => {
  it('uploads nothing until the permission box is ticked', async () => {
    const uploads = recordRequests('POST', '/settings/gallery')
    const { user } = renderAdmin({ path: '/settings/gallery' })
    const input = await screen.findByLabelText('Zgjidhni fotot')

    await user.upload(input, [jpeg('a.jpg')])

    expect(await screen.findByRole('alert')).toHaveTextContent('Shënoni kutinë e lejes')
    const box = screen.getByRole('checkbox', { name: /Kam lejen e personave/ })
    await waitFor(() => { expect(box).toHaveFocus() })
    expect(box).toHaveAttribute('aria-invalid', 'true')
    expect(uploads).toHaveLength(0)
  })

  it('uploads each photo with the permission and department, then lists it hidden', async () => {
    const sent = recordUploads()
    let next = 20
    // Answers at once without reading the multipart body (see recordUploads for why).
    server.use(http.post(`${STAFF_API}/settings/gallery`, () => {
      next += 1
      return HttpResponse.json(galleryItem(next, null, { isPublished: false, departmentId: 1 }), { status: 201 })
    }))
    const { user } = renderAdmin({ path: '/settings/gallery' })

    await user.click(await screen.findByRole('checkbox', { name: /Kam lejen e personave/ }))
    await user.selectOptions(screen.getByLabelText('Reparti për fotot e reja'), 'Meshkuj')
    await user.upload(screen.getByLabelText('Zgjidhni fotot'), [jpeg('one.jpg'), jpeg('two.jpg')])

    expect(await screen.findByText('2 nga 2 foto u ngarkuan.')).toBeInTheDocument()
    expect(sent().map((u) => ({ ...u.fields, file: u.fileName }))).toEqual([
      { peoplePermission: 'true', departmentId: '1', file: 'one.jpg' },
      { peoplePermission: 'true', departmentId: '1', file: 'two.jpg' },
    ])
    expect(screen.getByRole('heading', { name: 'Fotot (2)' })).toBeInTheDocument()
    expect(screen.getAllByText('E fshehur')).toHaveLength(2)
    // The permission covered these photos only.
    expect(screen.getByRole('checkbox', { name: /Kam lejen e personave/ })).not.toBeChecked()
  })

  it('reorders with the arrow buttons and keeps the focus on the moved photo', async () => {
    galleryOf([galleryItem(1, 'Fade'), galleryItem(2, 'Mjekër'), galleryItem(3, 'Ngjyrë')])
    const orders = recordRequests('PUT', '/settings/gallery/order')
    server.use(http.put(`${STAFF_API}/settings/gallery/order`, async ({ request }) => {
      const { ids } = (await request.json()) as { ids: number[] }
      return HttpResponse.json(ids.map((id, i) => galleryItem(id, ['Fade', 'Mjekër', 'Ngjyrë'][id - 1] ?? null, { sortOrder: i + 1 })))
    }))
    const { user } = renderAdmin({ path: '/settings/gallery' })

    const down = await screen.findByRole('button', { name: 'Lëviz poshtë: Fade' })
    expect(screen.getByRole('button', { name: 'Lëviz lart: Fade' })).toBeDisabled()
    await user.click(down)

    await waitFor(() => { expect(orders).toHaveLength(1) })
    expect(await orders[0]?.json()).toEqual({ ids: [2, 1, 3] })
    expect(screen.getByText('U zhvendos në vendin 2 nga 3.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lëviz poshtë: Fade' })).toHaveFocus()
    const cards = screen.getAllByRole('listitem')
    expect(within(cards[1] as HTMLElement).getByText('Foto 2 nga 3')).toBeInTheDocument()
    expect(within(cards[1] as HTMLElement).getByRole('img')).toHaveAccessibleName('Foto 2: Fade')

    // At the bottom the "down" button is disabled: the focus goes to "up".
    await user.click(screen.getByRole('button', { name: 'Lëviz poshtë: Fade' }))
    await waitFor(() => { expect(screen.getByRole('button', { name: 'Lëviz lart: Fade' })).toHaveFocus() } )
  })

  it('saves caption, department and published', async () => {
    galleryOf([galleryItem(1, null, { isPublished: false })])
    const saved = recordRequests('PUT', '/settings/gallery/1')
    server.use(http.put(`${STAFF_API}/settings/gallery/1`, () =>
      HttpResponse.json(galleryItem(1, 'Fade i ulët', { captionEn: 'Low fade', departmentId: 2 }))))
    const { user } = renderAdmin({ path: '/settings/gallery' })

    const save = await screen.findByRole('button', { name: 'Ruaj' })
    expect(save).toBeDisabled()                                    // nothing changed yet
    await user.type(screen.getByLabelText('Përshkrimi (shqip)'), 'Fade i ulët')
    await user.type(screen.getByLabelText('Përshkrimi (anglisht)'), 'Low fade')
    await user.selectOptions(screen.getByLabelText('Reparti'), 'Femra')
    await user.click(screen.getByRole('checkbox', { name: 'Shfaqe në faqe' }))
    await user.click(save)

    expect(await screen.findByText('Foto u ruajt.')).toBeInTheDocument()
    expect(await saved[0]?.json()).toEqual({ caption: 'Fade i ulët', captionEn: 'Low fade', departmentId: 2, isPublished: true })
    expect(screen.getByText('Në faqe')).toBeInTheDocument()
  })

  it('deletes a photo after a confirmation', async () => {
    galleryOf([galleryItem(1, 'Fade'), galleryItem(2, 'Mjekër')])
    const deleted = recordRequests('DELETE', '/settings/gallery/2')
    server.use(http.delete(`${STAFF_API}/settings/gallery/2`, () => new HttpResponse(null, { status: 204 })))
    const { user } = renderAdmin({ path: '/settings/gallery' })

    const second = (await screen.findAllByRole('listitem'))[1] as HTMLElement
    await user.click(within(second).getByRole('button', { name: 'Fshije' }))
    expect(within(second).getByText(/Ta fshijmë këtë foto\?/)).toBeInTheDocument()
    await user.click(within(second).getByRole('button', { name: 'Po, fshije' }))

    expect(await screen.findByRole('heading', { name: 'Fotot (1)' })).toBeInTheDocument()
    expect(deleted).toHaveLength(1)
    expect(screen.queryByRole('img', { name: /Mjekër/ })).not.toBeInTheDocument()
  })
})
