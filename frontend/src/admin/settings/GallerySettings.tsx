import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState, type ChangeEvent, type DragEvent, type SubmitEvent } from 'react'
import type { GalleryItem } from '../../api/settingsTypes'
import { formatLongDate } from '../../shared/format'
import { useAdmin } from '../adminContext'
import { useToast } from '../toastContext'
import { moveItem } from './galleryOrder'
import { checkImageFile, IMAGE_ACCEPT, uploadErrorKey } from './imageRules'
import { generalErrorKey } from './settingsRules'
import { settingsKeys, useGallery } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { QueryState } from './settingsUi'

const MAX_CAPTION = 300   // = the server's rule (GalleryImages.Caption)

/**
 * /admin/settings/gallery: add photos (only after the permission box is ticked; one request per photo, with
 * progress), then per photo the caption (sq/en, also the alt text), department and published switch; order
 * with up/down buttons everywhere and drag and drop where there is a mouse; delete.
 */
export function GallerySettings() {
  const gallery = useGallery()
  return (
    <>
      <GalleryUploader />
      <QueryState loading={gallery.isPending} failed={gallery.isError} onRetry={() => { void gallery.refetch() }}>
        {gallery.data && <GalleryList items={gallery.data} />}
      </QueryState>
    </>
  )
}

// ---------- uploading ----------

interface UploadRow {
  key: number
  name: string
  status: 'waiting' | 'uploading' | 'done' | 'error'
  percent: number
  error?: SettingsTextKey
}

function GalleryUploader() {
  const { s, pick } = useSettingsTexts()
  const { api, setup } = useAdmin()
  const queryClient = useQueryClient()
  const ids = useId()
  const [permission, setPermission] = useState(false)
  const [permissionError, setPermissionError] = useState(false)
  const [departmentId, setDepartmentId] = useState<number | null>(null)
  const [rows, setRows] = useState<UploadRow[]>([])
  const [busy, setBusy] = useState(false)
  const permissionBox = useRef<HTMLInputElement>(null)
  const abort = useRef<AbortController | null>(null)
  const nextKey = useRef(1)

  useEffect(() => () => abort.current?.abort(), [])
  // After the file dialog the focus is on the file input: move it to the box that needs ticking (once rendered).
  const [focusPermission, setFocusPermission] = useState(0)
  // Deferred a tick: some browsers give the focus back to the file input only after the change event.
  useEffect(() => {
    if (focusPermission === 0) return
    const timer = setTimeout(() => { permissionBox.current?.focus() }, 0)
    return () => { clearTimeout(timer) }
  }, [focusPermission])

  const update = (key: number, change: Partial<UploadRow>) => {
    setRows((current) => current.map((r) => (r.key === key ? { ...r, ...change } : r)))
  }

  const choose = async (event: ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(event.target.files ?? [])
    event.target.value = ''
    if (files.length === 0) return
    if (!permission) {
      setPermissionError(true)
      setFocusPermission((n) => n + 1)
      return
    }

    const batch = files.map((file) => {
      const problem = checkImageFile(file)
      return {
        file,
        row: {
          key: nextKey.current++, name: file.name, percent: 0,
          ...(problem ? { status: 'error' as const, error: problem } : { status: 'waiting' as const }),
        },
      }
    })
    setRows(batch.map((b) => b.row))
    setBusy(true)
    abort.current = new AbortController()
    const signal = abort.current.signal

    // One after the other: the server processes photos two at a time anyway, and the rate limit stays far away.
    for (const { file, row } of batch) {
      if (row.status === 'error' || signal.aborted) continue
      update(row.key, { status: 'uploading' })
      try {
        const item = await api.uploadGalleryPhoto(file, departmentId,
          (fraction) => { update(row.key, { percent: Math.round(fraction * 100) }) }, signal)
        queryClient.setQueryData<GalleryItem[]>(settingsKeys.gallery, (list) => [...(list ?? []), item])
        update(row.key, { status: 'done', percent: 100 })
      } catch (error) {
        if (error instanceof DOMException && error.name === 'AbortError') return
        update(row.key, { status: 'error', error: uploadErrorKey(error) })
      }
    }
    setBusy(false)
    // The permission covers "these photos": the next batch needs the box ticked again.
    setPermission(false)
  }

  const done = rows.filter((r) => r.status === 'done').length

  return (
    <section className="adm-settings__section adm-gallery-add" aria-labelledby={`${ids}-title`}>
      <h2 id={`${ids}-title`}>{s('gallery.add')}</h2>
      <p className="adm-hint">{s('gallery.addIntro')}</p>

      <div className="adm-check adm-gallery-add__permission">
        <input ref={permissionBox} id={`${ids}-permission`} type="checkbox" checked={permission} disabled={busy}
          aria-describedby={`${ids}-permission-hint${permissionError && !permission ? ` ${ids}-permission-error` : ''}`}
          aria-invalid={permissionError && !permission ? true : undefined}
          onChange={(e) => { setPermission(e.target.checked); if (e.target.checked) setPermissionError(false) }} />
        <label htmlFor={`${ids}-permission`}>{s('gallery.permission')}</label>
      </div>
      <p id={`${ids}-permission-hint`} className="adm-hint">{s('gallery.permissionHint')}</p>
      {permissionError && !permission && (
        <p id={`${ids}-permission-error`} className="adm-field__error" role="alert">{s('gallery.permissionMissing')}</p>
      )}

      <div className="adm-gallery-add__row">
        <div className="adm-field">
          <label htmlFor={`${ids}-department`}>{s('gallery.newDepartment')}</label>
          <select id={`${ids}-department`} value={departmentId ?? ''} disabled={busy}
            onChange={(e) => { setDepartmentId(e.target.value ? Number(e.target.value) : null) }}>
            <option value="">{s('gallery.noDepartment')}</option>
            {setup.departments.map((d) => <option key={d.id} value={d.id}>{pick(d.name, d.nameEn)}</option>)}
          </select>
        </div>
        <label className={busy ? 'adm-btn adm-btn--primary adm-file adm-file--busy' : 'adm-btn adm-btn--primary adm-file'}>
          <input type="file" className="adm-file__input" accept={IMAGE_ACCEPT} multiple disabled={busy}
            onChange={(e) => { void choose(e) }} />
          {s('gallery.choose')}
        </label>
      </div>

      {rows.length > 0 && (
        <div className="adm-gallery-uploads">
          <h3 className="adm-gallery-uploads__title">{s('gallery.uploadsTitle')}</h3>
          <ul>
            {rows.map((row) => (
              <li key={row.key} className={`adm-gallery-uploads__row adm-gallery-uploads__row--${row.status}`}>
                <span className="adm-gallery-uploads__name">{row.name}</span>
                {row.status === 'uploading' && <progress max={100} value={row.percent} aria-label={row.name} />}
                <span>
                  {row.status === 'waiting' && s('gallery.waiting')}
                  {row.status === 'uploading' && s('gallery.uploading', { percent: row.percent })}
                  {row.status === 'done' && s('gallery.uploaded')}
                  {row.status === 'error' && row.error && <span className="adm-field__error">{s(row.error)}</span>}
                </span>
              </li>
            ))}
          </ul>
          <p role="status" className="adm-muted">{busy ? '' : s('gallery.uploadsDone', { done, total: rows.length })}</p>
        </div>
      )}
    </section>
  )
}

// ---------- the list ----------

function GalleryList({ items }: { items: GalleryItem[] }) {
  const { s } = useSettingsTexts()
  const { api } = useAdmin()
  const queryClient = useQueryClient()
  const ids = useId()
  const [announcement, setAnnouncement] = useState('')
  const [orderError, setOrderError] = useState(false)
  const [dragId, setDragId] = useState<number | null>(null)
  const [overId, setOverId] = useState<number | null>(null)
  // After a move with the buttons, the same button of the moved photo keeps the focus (or the other one at an end).
  const focusAfterMove = useRef<{ id: number; index: number; direction: 'up' | 'down' } | null>(null)
  const listRef = useRef<HTMLOListElement>(null)

  const reorder = useMutation({
    mutationFn: (order: number[]) => api.reorderGallery(order),
    onSuccess: (saved) => { queryClient.setQueryData(settingsKeys.gallery, saved) },
    onError: () => {
      setOrderError(true)
      void queryClient.invalidateQueries({ queryKey: settingsKeys.gallery })
    },
  })

  const move = (from: number, to: number, focus?: 'up' | 'down') => {
    if (to < 0 || to >= items.length || from === to) return
    const next = moveItem(items, from, to)
    const moved = items[from]
    if (!moved) return
    setOrderError(false)
    queryClient.setQueryData(settingsKeys.gallery, next)     // at once; the server answer confirms it
    reorder.mutate(next.map((i) => i.id))
    setAnnouncement(s('gallery.moved', { position: to + 1, count: items.length }))
    if (focus) focusAfterMove.current = { id: moved.id, index: to, direction: focus }
  }

  useEffect(() => {
    const target = focusAfterMove.current
    // The new order reaches this list a moment after the click (TanStack Query batches): wait for it.
    if (!target || !listRef.current || items[target.index]?.id !== target.id) return
    focusAfterMove.current = null
    const card = listRef.current.querySelector(`[data-gallery-id="${String(target.id)}"]`)
    const wanted = card?.querySelector<HTMLButtonElement>(`[data-move="${target.direction}"]`)
    const other = card?.querySelector<HTMLButtonElement>(`[data-move="${target.direction === 'up' ? 'down' : 'up'}"]`)
    ;(wanted && !wanted.disabled ? wanted : other)?.focus()
  })

  const drop = (event: DragEvent, overIndex: number) => {
    event.preventDefault()
    const from = items.findIndex((i) => i.id === dragId)
    setDragId(null)
    setOverId(null)
    if (from >= 0) move(from, overIndex)
  }

  return (
    <section className="adm-settings__section" aria-labelledby={`${ids}-title`}>
      <h2 id={`${ids}-title`}>{s('gallery.listTitle', { count: items.length })}</h2>
      <p className="adm-visually-hidden" role="status">{announcement}</p>
      {orderError && <p className="adm-alert" role="alert">{s('gallery.orderFailed')}</p>}
      {items.length === 0 ? (
        <p className="adm-muted">{s('gallery.empty')}</p>
      ) : (
        <ol ref={listRef} className="adm-gallery-list">
          {items.map((item, index) => (
            <li key={item.id} data-gallery-id={item.id}
              className={[
                'adm-gallery-card',
                dragId === item.id ? 'adm-gallery-card--dragging' : '',
                overId === item.id && dragId !== item.id ? 'adm-gallery-card--over' : '',
              ].join(' ')}
              draggable={dragId === item.id}
              onDragStart={(e) => { e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', String(item.id)) }}
              onDragEnd={() => { setDragId(null); setOverId(null) }}
              onDragOver={(e) => { if (dragId !== null) { e.preventDefault(); setOverId(item.id) } }}
              onDrop={(e) => { drop(e, index) }}>
              <GalleryCard item={item} index={index} count={items.length}
                onMove={(to, focus) => { move(index, to, focus) }}
                onGrab={(grab) => { setDragId(grab ? item.id : null) }} />
            </li>
          ))}
        </ol>
      )}
    </section>
  )
}

function GalleryCard({ item, index, count, onMove, onGrab }: {
  item: GalleryItem
  index: number
  count: number
  onMove: (to: number, focus: 'up' | 'down') => void
  onGrab: (grab: boolean) => void
}) {
  const { s, pick, language } = useSettingsTexts()
  const { api, setup } = useAdmin()
  const toast = useToast()
  const queryClient = useQueryClient()
  const ids = useId()
  const [caption, setCaption] = useState(item.caption ?? '')
  const [captionEn, setCaptionEn] = useState(item.captionEn ?? '')
  const [departmentId, setDepartmentId] = useState<number | null>(item.departmentId)
  const [isPublished, setIsPublished] = useState(item.isPublished)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [error, setError] = useState<SettingsTextKey | null>(null)

  const dirty = caption !== (item.caption ?? '') || captionEn !== (item.captionEn ?? '')
    || departmentId !== item.departmentId || isPublished !== item.isPublished
  const tooLong = caption.trim().length > MAX_CAPTION || captionEn.trim().length > MAX_CAPTION

  const save = useMutation({
    mutationFn: () => api.updateGalleryPhoto(item.id, { caption, captionEn, departmentId, isPublished }),
    onSuccess: (saved) => {
      setError(null)
      setCaption(saved.caption ?? '')
      setCaptionEn(saved.captionEn ?? '')
      queryClient.setQueryData<GalleryItem[]>(settingsKeys.gallery, (list) => list?.map((i) => (i.id === saved.id ? saved : i)))
      toast({ tone: 'success', message: s('gallery.saved') })
    },
    onError: (e) => { setError(generalErrorKey(e)) },
  })

  const remove = useMutation({
    mutationFn: () => api.deleteGalleryPhoto(item.id),
    onSuccess: () => {
      queryClient.setQueryData<GalleryItem[]>(settingsKeys.gallery, (list) => list?.filter((i) => i.id !== item.id))
      toast({ tone: 'success', message: s('gallery.deleted') })
    },
    onError: (e) => { setError(generalErrorKey(e)) },
  })

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (tooLong || !dirty || save.isPending) return
    save.mutate()
  }

  const label = pick(item.caption ?? '', item.captionEn) || s('gallery.noCaption')
  const date = formatLongDate(language, item.createdUtc.slice(0, 10))
  const position = index + 1

  return (
    <form className="adm-gallery-card__body" onSubmit={submit} aria-labelledby={`${ids}-position`}>
      <div className="adm-gallery-card__photo">
        <img src={item.url} srcSet={item.srcset || undefined} sizes="10rem" width={item.width ?? 160} height={item.height ?? 200}
          alt={s('gallery.photoAlt', { position, caption: label })} loading="lazy" />
        <span className={item.isPublished ? 'adm-badge adm-badge--completed' : 'adm-badge'}>
          {s(item.isPublished ? 'gallery.statusPublished' : 'gallery.statusHidden')}
        </span>
      </div>

      <div className="adm-gallery-card__fields">
        <p id={`${ids}-position`} className="adm-gallery-card__position">{s('gallery.position', { position, count })}</p>
        <div className="adm-field">
          <label htmlFor={`${ids}-caption`}>{s('gallery.caption')}</label>
          <input id={`${ids}-caption`} value={caption} maxLength={MAX_CAPTION} aria-describedby={`${ids}-caption-hint`}
            onChange={(e) => { setCaption(e.target.value) }} />
        </div>
        <p id={`${ids}-caption-hint`} className="adm-hint">{s('gallery.captionHint')}</p>
        <div className="adm-field">
          <label htmlFor={`${ids}-caption-en`}>{s('gallery.captionEn')}</label>
          <input id={`${ids}-caption-en`} value={captionEn} maxLength={MAX_CAPTION} lang="en"
            onChange={(e) => { setCaptionEn(e.target.value) }} />
        </div>
        <div className="adm-gallery-card__row">
          <div className="adm-field">
            <label htmlFor={`${ids}-department`}>{s('gallery.department')}</label>
            <select id={`${ids}-department`} value={departmentId ?? ''}
              onChange={(e) => { setDepartmentId(e.target.value ? Number(e.target.value) : null) }}>
              <option value="">{s('gallery.noDepartment')}</option>
              {setup.departments.map((d) => <option key={d.id} value={d.id}>{pick(d.name, d.nameEn)}</option>)}
            </select>
          </div>
          <div className="adm-check">
            <input id={`${ids}-published`} type="checkbox" checked={isPublished}
              onChange={(e) => { setIsPublished(e.target.checked) }} />
            <label htmlFor={`${ids}-published`}>{s('gallery.published')}</label>
          </div>
        </div>
        <p className="adm-muted adm-gallery-card__meta">
          {item.uploadedBy ? s('gallery.uploadedBy', { name: item.uploadedBy, date }) : s('gallery.uploadedOn', { date })}
          {!item.srcset && ` · ${s('gallery.placeholder')}`}
        </p>
        {error && <p className="adm-field__error" role="alert">{s(error)}</p>}

        <div className="adm-actions adm-gallery-card__actions">
          {confirmDelete ? (
            <>
              <span role="status">{s('gallery.deleteConfirm')}</span>
              <button type="button" className="adm-btn adm-btn--danger" disabled={remove.isPending}
                onClick={() => { remove.mutate() }}>{s('gallery.deleteYes')}</button>
              <button type="button" className="adm-btn" onClick={() => { setConfirmDelete(false) }}>{s('gallery.keep')}</button>
            </>
          ) : (
            <>
              <button type="submit" className="adm-btn adm-btn--primary" disabled={!dirty || tooLong || save.isPending}>
                {s('gallery.save')}
              </button>
              <button type="button" className="adm-btn adm-btn--small" data-move="up" disabled={index === 0}
                aria-label={s('gallery.moveUp', { caption: label })} onClick={() => { onMove(index - 1, 'up') }}>↑</button>
              <button type="button" className="adm-btn adm-btn--small" data-move="down" disabled={index === count - 1}
                aria-label={s('gallery.moveDown', { caption: label })} onClick={() => { onMove(index + 1, 'down') }}>↓</button>
              {/* Mouse only (hidden on touch screens): the buttons are the keyboard and phone way. */}
              <span className="adm-gallery-card__handle" aria-hidden="true" title={s('gallery.drag', { caption: label })}
                onPointerDown={() => { onGrab(true) }} onPointerUp={() => { onGrab(false) }}>⠿</span>
              <button type="button" className="adm-btn adm-btn--ghost adm-gallery-card__delete"
                onClick={() => { setConfirmDelete(true) }}>{s('gallery.delete')}</button>
            </>
          )}
        </div>
      </div>
    </form>
  )
}
