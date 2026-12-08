import { useCallback, useMemo, useRef, useState, type ReactNode } from 'react'
import { ToastContext, type ShowToast, type Toast } from './toastContext'

// Short messages in a corner ("Booked: …", "New online booking …"). The region is aria-live="polite",
// so screen readers read new messages without interrupting. A toast with an action stays longer.

export function ToastProvider({ children, closeLabel }: { children: ReactNode; closeLabel: string }) {
  const [toasts, setToasts] = useState<Toast[]>([])
  const nextId = useRef(1)

  const dismiss = useCallback((id: number) => { setToasts((list) => list.filter((t) => t.id !== id)) }, [])

  const show = useCallback<ShowToast>((toast) => {
    const id = nextId.current++
    setToasts((list) => [...list.slice(-3), { ...toast, id }]) // at most four on screen
    setTimeout(() => { dismiss(id) }, toast.action ? 15_000 : 6_000)
  }, [dismiss])

  const value = useMemo(() => show, [show])

  return (
    <ToastContext value={value}>
      {children}
      <div className="adm-toasts" role="status" aria-live="polite">
        {toasts.map((toast) => (
          <div key={toast.id} className={`adm-toast adm-toast--${toast.tone}`}>
            <span>{toast.message}</span>
            {toast.action && (
              <button type="button" className="adm-btn adm-btn--small" onClick={() => {
                toast.action?.onClick()
                dismiss(toast.id)
              }}>
                {toast.action.label}
              </button>
            )}
            <button type="button" className="adm-icon-btn" aria-label={closeLabel} onClick={() => { dismiss(toast.id) }}>
              ×
            </button>
          </div>
        ))}
      </div>
    </ToastContext>
  )
}
