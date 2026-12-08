import { createContext, useContext } from 'react'

export interface Toast {
  id: number
  message: string
  tone: 'info' | 'success' | 'error'
  action?: { label: string; onClick: () => void }
}

export type ShowToast = (toast: Omit<Toast, 'id'>) => void

export const ToastContext = createContext<ShowToast | null>(null)

export function useToast(): ShowToast {
  const show = useContext(ToastContext)
  if (!show) throw new Error('useToast() must be used inside <ToastProvider>.')
  return show
}

