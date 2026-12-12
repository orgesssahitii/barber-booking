import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState, type ChangeEvent } from 'react'
import type { ImagePurpose, ShopImages, ShopImageSlot, UploadedImage } from '../../api/settingsTypes'
import type { BrandImage } from '../adminConfig'
import { useAdmin } from '../adminContext'
import { useToast } from '../toastContext'
import { checkImageFile, IMAGE_ACCEPT, uploadErrorKey } from './imageRules'
import { generalErrorKey } from './settingsRules'
import { settingsKeys, useShopImages } from './settingsState'
import { useSettingsTexts, type SettingsTextKey } from './settingsTexts'
import { QueryState } from './settingsUi'

const PURPOSE: Record<ShopImageSlot, ImagePurpose> = { logo: 'Logo', logoMark: 'LogoMark', hero: 'Hero' }

/**
 * Logo, square icon and home-page photo. A chosen file is uploaded at once (with progress) and shown as a
 * preview next to the current one; only "Use this" puts it on the website. "Discard" deletes it again (and an
 * upload nobody decided about is deleted by the server after a day). Logos are previewed on the dark colour of
 * the header: they are made for dark backgrounds.
 */
export function ProfileImages() {
  const { s } = useSettingsTexts()
  const images = useShopImages()
  const ids = useId()
  return (
    <section aria-labelledby={`${ids}-title`} className="adm-settings__section">
      <h2 id={`${ids}-title`}>{s('images.title')}</h2>
      <p className="adm-hint">{s('images.intro')}</p>
      <QueryState loading={images.isPending} failed={images.isError} onRetry={() => { void images.refetch() }}>
        {images.data && (
          <div className="adm-images">
            <ImageSlot slot="logo" current={images.data.logo} />
            <ImageSlot slot="logoMark" current={images.data.logoMark} />
            <ImageSlot slot="hero" current={images.data.hero} />
          </div>
        )}
      </QueryState>
    </section>
  )
}

const TITLE: Record<ShopImageSlot, SettingsTextKey> = { logo: 'images.logo', logoMark: 'images.logoMark', hero: 'images.hero' }
const HINT: Record<ShopImageSlot, SettingsTextKey> = { logo: 'images.logoHint', logoMark: 'images.logoMarkHint', hero: 'images.heroHint' }

function ImageSlot({ slot, current }: { slot: ShopImageSlot; current: UploadedImage | null }) {
  const { s } = useSettingsTexts()
  const { api, config } = useAdmin()
  const toast = useToast()
  const queryClient = useQueryClient()
  const ids = useId()
  const [pending, setPending] = useState<UploadedImage | null>(null)
  const [progress, setProgress] = useState<number | null>(null)
  const [error, setError] = useState<SettingsTextKey | null>(null)
  const [confirmRemove, setConfirmRemove] = useState(false)
  const abort = useRef<AbortController | null>(null)
  const useButton = useRef<HTMLButtonElement>(null)

  // Leaving the page mid-upload stops it.
  useEffect(() => () => abort.current?.abort(), [])
  // A finished upload: the decision buttons take the focus (keyboard and screen reader users land there).
  useEffect(() => { if (pending) useButton.current?.focus() }, [pending])

  const saved = (images: ShopImages, message: SettingsTextKey) => {
    queryClient.setQueryData(settingsKeys.images, images)
    toast({ tone: 'success', message: s(message) })
  }

  const upload = useMutation({
    mutationFn: (file: File) => {
      abort.current = new AbortController()
      return api.uploadImage(file, PURPOSE[slot], (fraction) => { setProgress(Math.round(fraction * 100)) }, abort.current.signal)
    },
    onMutate: () => { setProgress(0); setError(null) },
    onSuccess: (image) => { setPending(image) },
    onError: (e) => { if (!(e instanceof DOMException && e.name === 'AbortError')) setError(uploadErrorKey(e)) },
    onSettled: () => { setProgress(null) },
  })

  const use = useMutation({
    mutationFn: (image: UploadedImage) => api.setShopImage(slot, image.id),
    onSuccess: (images) => { setPending(null); saved(images, 'images.saved') },
    onError: (e) => { setError(generalErrorKey(e)) },
  })

  const discard = useMutation({
    mutationFn: (image: UploadedImage) => api.discardImage(image.id),
    // Even if the delete fails, the preview goes: the server removes unused uploads after a day.
    onSettled: () => { setPending(null) },
  })

  const remove = useMutation({
    mutationFn: () => api.removeShopImage(slot),
    onSuccess: (images) => { setConfirmRemove(false); saved(images, 'images.removed') },
    onError: (e) => { setError(generalErrorKey(e)) },
  })

  const choose = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    event.target.value = ''                      // the same file can be chosen again after an error
    if (!file) return
    const problem = checkImageFile(file)
    if (problem) { setError(problem); return }
    if (pending) discard.mutate(pending)         // a second choice replaces the unused first one
    upload.mutate(file)
  }

  const busy = upload.isPending || use.isPending || remove.isPending
  const fallbackDefault: BrandImage | null = slot === 'logo' ? config.defaultLogo : slot === 'logoMark' ? config.defaultLogoMark : null
  const fallback = slot === 'logoMark' ? null : fallbackDefault
  const hintId = `${ids}-hint`

  return (
    <article className={`adm-image-slot adm-image-slot--${slot}`} aria-labelledby={`${ids}-title`}>
      <h3 id={`${ids}-title`}>{s(TITLE[slot])}</h3>
      <p id={hintId} className="adm-hint">{s(HINT[slot])}</p>

      <div className="adm-image-slot__previews">
        <figure className="adm-image-slot__figure">
          <figcaption>{s('images.current')}</figcaption>
          <Preview slot={slot} image={current} fallback={fallback} />
          {!current && <p className="adm-muted adm-image-slot__note">
            {s(slot === 'logo' ? 'images.default' : slot === 'logoMark' ? 'images.noMark' : 'images.noHero')}
          </p>}
        </figure>
        {pending && (
          <figure className="adm-image-slot__figure adm-image-slot__figure--new">
            <figcaption>{s('images.new')}</figcaption>
            <Preview slot={slot} image={pending} fallback={null} />
          </figure>
        )}
      </div>

      {progress !== null && (
        <div className="adm-progress">
          <progress max={100} value={progress} aria-labelledby={`${ids}-progress`} />
          <span id={`${ids}-progress`} role="status">{s('images.uploading', { percent: progress })}</span>
        </div>
      )}
      {error && <p className="adm-field__error" role="alert">{s(error)}</p>}

      <div className="adm-actions adm-image-slot__actions">
        {pending ? (
          <>
            <button ref={useButton} type="button" className="adm-btn adm-btn--primary" disabled={busy}
              onClick={() => { use.mutate(pending) }}>{s('images.use')}</button>
            <button type="button" className="adm-btn" disabled={busy} onClick={() => { discard.mutate(pending) }}>{s('images.discard')}</button>
          </>
        ) : confirmRemove ? (
          <>
            <span role="status">{s('images.removeConfirm', { fallback: s(`images.fallback.${slot}`) })}</span>
            <button type="button" className="adm-btn adm-btn--danger" disabled={busy} onClick={() => { remove.mutate() }}>{s('images.removeYes')}</button>
            <button type="button" className="adm-btn" onClick={() => { setConfirmRemove(false) }}>{s('images.keep')}</button>
          </>
        ) : (
          <>
            {/* A real file input (keyboard + screen readers), styled through its label. */}
            <label className={busy ? 'adm-btn adm-file adm-file--busy' : 'adm-btn adm-file'}>
              <input type="file" className="adm-file__input" accept={IMAGE_ACCEPT} disabled={busy}
                aria-describedby={hintId} onChange={choose} />
              {s('images.choose')}
            </label>
            {current && (
              <button type="button" className="adm-btn adm-btn--ghost" disabled={busy}
                onClick={() => { setConfirmRemove(true) }}>{s('images.remove')}</button>
            )}
          </>
        )}
      </div>
    </article>
  )
}

/** Logo and icon on the header's dark colour (as the website shows them); the photo as a wide crop. */
function Preview({ slot, image, fallback }: { slot: ShopImageSlot; image: UploadedImage | null; fallback: BrandImage | null }) {
  const { s } = useSettingsTexts()
  const { setup } = useAdmin()
  const name = setup.shop.name
  if (slot === 'hero') {
    return (
      <div className="adm-hero-preview">
        {image && <img src={image.variants[0]?.url ?? image.url} width={image.width} height={image.height} alt={s('images.previewAlt', { name })} />}
      </div>
    )
  }
  const shown = image ? { url: image.variants[0]?.url ?? image.url, width: image.width, height: image.height } : fallback
  return (
    <div className={slot === 'logo' ? 'adm-logo-preview' : 'adm-logo-preview adm-logo-preview--mark'}>
      {shown && <img src={shown.url} width={shown.width} height={shown.height} alt={s('images.previewAlt', { name })} />}
    </div>
  )
}
