import { useEffect, useId, useRef, type ReactNode } from 'react'

/**
 * A side panel (bottom sheet on phones) built on the native <dialog> opened with showModal(): the browser
 * then keeps keyboard focus inside it, closes it with Escape, makes the page behind it inert for screen
 * readers, and gives focus back to the button that opened it when it closes.
 * A field with data-autofocus gets the focus when it opens.
 */
export function Drawer({ title, closeLabel, onClose, children, wide }: {
  title: string
  closeLabel: string
  onClose: () => void
  children: ReactNode
  wide?: boolean
}) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const onCloseRef = useRef(onClose)
  useEffect(() => { onCloseRef.current = onClose })

  useEffect(() => {
    const dialog = ref.current
    if (!dialog) return
    // The close event is queued, not fired at once. In development React mounts, unmounts and mounts again
    // (StrictMode): the cleanup's close() then reports itself only after the second mount has reopened the
    // dialog. A close event that arrives while the dialog is open again is stale, so it is ignored.
    const handleClose = () => { if (!dialog.open) onCloseRef.current() }
    dialog.addEventListener('close', handleClose)
    if (!dialog.open) dialog.showModal()
    // showModal() focuses the first focusable element (the close button). A form marks the field to
    // start in with data-autofocus instead (React's autoFocus runs before showModal and is overridden).
    dialog.querySelector<HTMLElement>('[data-autofocus]')?.focus()
    return () => {
      // Unmounting (the URL no longer asks for the panel): close without reporting it as the user's action.
      dialog.removeEventListener('close', handleClose)
      if (dialog.open) dialog.close()
    }
  }, [])

  return (
    <dialog
      ref={ref}
      className={`adm-drawer${wide ? ' adm-drawer--wide' : ''}`}
      aria-labelledby={titleId}
      onClick={(event) => { if (event.target === ref.current) ref.current.close() }} // a click on the backdrop
    >
      <div className="adm-drawer__inner">
        <header className="adm-drawer__head">
          <h2 id={titleId}>{title}</h2>
          <button type="button" className="adm-icon-btn" aria-label={closeLabel} onClick={() => ref.current?.close()}>×</button>
        </header>
        <div className="adm-drawer__body">{children}</div>
      </div>
    </dialog>
  )
}
