import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useMemo, useRef, useState, type SubmitEvent, type KeyboardEvent, type ReactNode } from 'react'
import type { CustomerMatch, StaffAppointment, StaffBookingSource } from '../api/staffTypes'
import { normalizePhone } from '../shared/phone'
import { formatLongDate, formatPrice, formatWhen } from '../shared/format'
import type { IsoDate } from '../shared/dates'
import { useAdmin, useAdminTexts } from './adminContext'
import { Drawer } from './Drawer'
import { staffKeys, storeAppointment } from './queries'
import { describeStaffError, failureKey, type StaffFailure } from './staffErrors'
import { StaffFailureAlert } from './StaffFailureAlert'
import { useToast } from './toastContext'
import type { AdminTextKey } from './texts'

// A booking taken on the phone, from an Instagram message or at the desk, in about ten seconds:
//   type the phone number -> a known customer appears, Enter picks them (name filled in)
//   service and staff are pre-chosen from the column you clicked, the time from where you clicked
//   Enter books. If the time breaks a soft rule, the answer says which and "Book anyway" confirms.
// Someone walking in may give no phone number (source Walk-in, phone left empty): then only the name is needed,
// and they become a new customer every time (without a number nobody can tell two visits apart).

const sources: StaffBookingSource[] = ['Phone', 'Instagram', 'WalkIn']
const sourceKey = 'bb.admin.source'

interface Prefill {
  staffId: number | null
  at: string | null
}

type FieldName = 'phone' | 'name' | 'service' | 'staff' | 'time' | 'notes'

const serverFields: Record<string, FieldName> = {
  customerPhone: 'phone', customerName: 'name', serviceId: 'service', staffId: 'staff', startLocal: 'time', notes: 'notes',
}

export function QuickAddDrawer({ prefill, defaultDate, departmentId, onClose }: {
  prefill: Prefill
  defaultDate: IsoDate
  departmentId: number | null
  onClose: () => void
}) {
  const { t } = useAdminTexts()
  return (
    <Drawer title={t('quick.title')} closeLabel={t('button.close')} onClose={onClose}>
      <QuickAddForm prefill={prefill} defaultDate={defaultDate} departmentId={departmentId} onDone={onClose} />
    </Drawer>
  )
}

function QuickAddForm({ prefill, defaultDate, departmentId, onDone }: {
  prefill: Prefill
  defaultDate: IsoDate
  departmentId: number | null
  onDone: () => void
}) {
  const { t, pick, language } = useAdminTexts()
  const { api, setup, me, staffById } = useAdmin()
  const queryClient = useQueryClient()
  const toast = useToast()
  const ids = useId()

  // Pre-choices: the clicked column, else the user themselves if they take bookings.
  const initialStaff = prefill.staffId !== null && staffById.get(prefill.staffId)?.serviceIds.length
    ? prefill.staffId
    : staffById.get(me.staffId)?.serviceIds.length ? me.staffId : null
  const servicesFor = (staffId: number | null) => setup.services.filter((s) =>
    (departmentId === null || s.departmentId === departmentId)
    && (staffId === null || staffById.get(staffId)?.serviceIds.includes(s.id)))
  const initialService = servicesFor(initialStaff)[0]?.id ?? null

  const [lookup, setLookup] = useState('')
  const [customer, setCustomer] = useState<CustomerMatch | null>(null)
  const [name, setName] = useState('')
  const [serviceId, setServiceId] = useState<number | null>(initialService)
  const [staffId, setStaffId] = useState<number | null>(initialStaff)
  const [date, setDate] = useState(prefill.at?.slice(0, 10) ?? defaultDate)
  const [time, setTime] = useState(prefill.at?.slice(11, 16) ?? '')
  const [source, setSource] = useState<StaffBookingSource>(() => {
    const saved = localStorage.getItem(sourceKey)
    return sources.includes(saved as StaffBookingSource) ? saved as StaffBookingSource : 'Phone'
  })
  const [notes, setNotes] = useState('')
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({})
  const [failure, setFailure] = useState<StaffFailure | null>(null)

  const services = servicesFor(null)
  const staffOptions = setup.staff.filter((s) => serviceId !== null && s.serviceIds.includes(serviceId))
  const selectedService = services.find((s) => s.id === serviceId)
  const noPhone = !customer && source === 'WalkIn' && lookup.trim() === ''

  const book = useMutation({
    mutationFn: (overrideWarnings: boolean) => api.quickAdd({
      customerPhone: customer?.phone ?? (noPhone ? null : lookup),
      customerName: customer ? null : name.trim() || null,
      serviceId: serviceId ?? 0,
      staffId: staffId ?? 0,
      startLocal: `${date}T${time}`,
      source,
      notes: notes.trim() || null,
      overrideWarnings,
    }),
    onMutate: () => { setFailure(null) },
    onSuccess: (saved: StaffAppointment) => {
      storeAppointment(queryClient, saved)
      localStorage.setItem(sourceKey, source)
      toast({ tone: 'success', message: t('toast.booked', { name: saved.customerName, when: formatWhen(language, saved.startLocal) }) })
      onDone()
    },
    onError: (error) => {
      const described = describeStaffError(error, staffId)
      if (described.kind === 'fields') {
        const mapped: Partial<Record<FieldName, string>> = {}
        for (const [field, messages] of Object.entries(described.fields)) {
          const target = serverFields[field]
          if (target && messages[0]) mapped[target] = messages[0]
        }
        setErrors(mapped)
      }
      setFailure(described)
    },
  })

  const validate = (): Partial<Record<FieldName, string>> => {
    const found: Partial<Record<FieldName, string>> = {}
    if (!customer && !noPhone && !normalizePhone(lookup)) {
      found.phone = lookup.trim() === '' ? t('quick.phone.required') : t('quick.phone.invalid')
    }
    if (!customer && !name.trim()) found.name = t('quick.name.required')
    if (serviceId === null) found.service = t('quick.service.required')
    if (staffId === null) found.staff = staffOptions.length ? t('quick.staff.required') : t('quick.noStaffForService')
    if (!date || !/^\d{2}:\d{2}$/.test(time)) found.time = t('quick.time.required')
    return found
  }

  const formRef = useRef<HTMLFormElement>(null)
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (book.isPending) return
    const found = validate()
    setErrors(found)
    const first = (Object.keys(found) as FieldName[])[0]
    if (first) {
      formRef.current?.querySelector<HTMLElement>(`[data-field="${first}"]`)?.focus()
      return
    }
    book.mutate(false)
  }

  const errorProps = (field: FieldName) => ({
    'data-field': field,
    'aria-invalid': !!errors[field],
    ...(errors[field] ? { 'aria-describedby': `${ids}-${field}-error` } : {}),
  })
  const errorText = (field: FieldName) => errors[field] && (
    <span id={`${ids}-${field}-error`} className="adm-field__error">{errors[field]}</span>
  )

  return (
    <form ref={formRef} className="adm-form" onSubmit={submit} noValidate>
      <CustomerLookup
        value={lookup}
        customer={customer}
        onChange={(text) => { setLookup(text); setCustomer(null); setErrors((e) => { const next = { ...e }; delete next.phone; return next }) }}
        onPick={(match) => { setCustomer(match); setLookup(match.phone); setName(match.name) }}
        inputProps={errorProps('phone')}
        error={errorText('phone')}
        hint={source === 'WalkIn' ? t('quick.phone.optionalHint') : t('quick.phone.hint')}
      />

      {customer ? (
        <p className="adm-known">
          <strong>{t('quick.known')}:</strong> {customer.name}
          {customer.noShowCount > 0 && <span className="adm-badge adm-badge--warn">{customer.noShowCount} × {t('status.NoShow')}</span>}
          <span className="adm-muted">
            {customer.lastVisitLocal ? t('quick.lastVisit', { date: formatLongDate(language, customer.lastVisitLocal.slice(0, 10)) }) : t('quick.noVisit')}
          </span>
        </p>
      ) : (
        <label className="adm-field">
          <span>{t('quick.name')}</span>
          <input type="text" value={name} maxLength={150} autoComplete="off" {...errorProps('name')}
            onChange={(e) => { setName(e.target.value) }} />
          {errorText('name')}
        </label>
      )}

      <label className="adm-field">
        <span>{t('quick.service')}</span>
        <select value={serviceId ?? ''} {...errorProps('service')} onChange={(e) => {
          const next = Number(e.target.value) || null
          setServiceId(next)
          setFailure(null)
          // Keep the staff member if they offer it; if exactly one person does, choose them.
          const offering = setup.staff.filter((s) => next !== null && s.serviceIds.includes(next))
          if (!offering.some((s) => s.id === staffId)) setStaffId(offering.length === 1 ? offering[0]?.id ?? null : null)
        }}>
          <option value="">—</option>
          {setup.departments.filter((d) => departmentId === null || d.id === departmentId).map((d) => (
            <optgroup key={d.id} label={pick(d.name, d.nameEn)}>
              {services.filter((s) => s.departmentId === d.id).map((s) => (
                <option key={s.id} value={s.id}>
                  {pick(s.name, s.nameEn)} · {s.durationMinutes} min · {formatPrice(language, s.price)}
                </option>
              ))}
            </optgroup>
          ))}
        </select>
        {errorText('service')}
      </label>

      <label className="adm-field">
        <span>{t('quick.staff')}</span>
        <select value={staffId ?? ''} {...errorProps('staff')} onChange={(e) => { setStaffId(Number(e.target.value) || null); setFailure(null) }}>
          <option value="">—</option>
          {staffOptions.map((s) => <option key={s.id} value={s.id}>{s.displayName}</option>)}
        </select>
        {errorText('staff')}
      </label>

      <div className="adm-form__row">
        <label className="adm-field">
          <span>{t('quick.date')}</span>
          <input type="date" value={date} onChange={(e) => { setDate(e.target.value); setFailure(null) }} />
        </label>
        <label className="adm-field">
          <span>{t('quick.time')}</span>
          <input type="time" step={300} value={time} {...errorProps('time')}
            onChange={(e) => { setTime(e.target.value); setFailure(null) }} />
        </label>
      </div>
      {errorText('time')}

      <fieldset className="adm-segmented">
        <legend>{t('quick.source')}</legend>
        {sources.map((s) => (
          <label key={s} className="adm-segmented__option">
            <input type="radio" name={`${ids}-source`} value={s} checked={source === s}
              onChange={() => { setSource(s); setErrors((e) => { const next = { ...e }; delete next.phone; return next }) }} />
            <span>{t(`source.${s}` as AdminTextKey)}</span>
          </label>
        ))}
      </fieldset>

      <label className="adm-field">
        <span>{t('quick.notes')}</span>
        <textarea rows={2} maxLength={500} value={notes} {...errorProps('notes')} onChange={(e) => { setNotes(e.target.value) }} />
        {errorText('notes')}
      </label>

      {/* The answer sits right above the button, always in view (the form scrolls behind it). */}
      <div className="adm-actions adm-actions--sticky">
        {failure && (
          <StaffFailureAlert key={failureKey(failure)} failure={failure} overrideLabel="problem.bookAnyway" pending={book.isPending}
            onOverride={() => { book.mutate(true) }}
            onPickTime={(picked) => { setTime(picked); setFailure(null) }} />
        )}

        <button type="submit" className="adm-btn adm-btn--primary" disabled={book.isPending}>
          {book.isPending ? t('quick.saving') : t('quick.submit')}
          {selectedService && !book.isPending && <span className="adm-btn__meta"> · {formatPrice(language, selectedService.price)}</span>}
        </button>
      </div>
    </form>
  )
}

/**
 * Phone (or name) with suggestions: an ARIA combobox. Focus stays in the text box; arrow keys move a
 * highlight through the list (aria-activedescendant tells screen readers which one), Enter picks it,
 * Escape closes the list.
 */
function CustomerLookup({ value, customer, onChange, onPick, inputProps, error, hint }: {
  value: string
  customer: CustomerMatch | null
  onChange: (text: string) => void
  onPick: (match: CustomerMatch) => void
  inputProps: Record<string, unknown>
  error: ReactNode
  hint: string
}) {
  const { t } = useAdminTexts()
  const { api } = useAdmin()
  const ids = useId()
  const [search, setSearch] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)

  // Wait until typing pauses (250 ms) before asking the server.
  useEffect(() => {
    const timer = setTimeout(() => { setSearch(value.trim()) }, 250)
    return () => { clearTimeout(timer) }
  }, [value])

  const matches = useQuery({
    queryKey: staffKeys.customers(search),
    queryFn: ({ signal }) => api.searchCustomers(search, signal),
    enabled: search.length >= 2 && !customer,
    staleTime: 10_000,
  })

  const list = useMemo(() => (customer ? [] : (matches.data ?? []).slice(0, 6)), [customer, matches.data])
  const expanded = open && list.length > 0

  // Typed a full number that belongs to a known customer: take them without asking.
  useEffect(() => {
    if (customer) return
    const typed = normalizePhone(value)
    const exact = typed ? list.find((m) => m.phone === typed) : undefined
    if (exact) onPick(exact)
  }, [customer, list, value, onPick])

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (!expanded) return
    if (event.key === 'ArrowDown') { event.preventDefault(); setActive((i) => (i + 1) % list.length) }
    else if (event.key === 'ArrowUp') { event.preventDefault(); setActive((i) => (i - 1 + list.length) % list.length) }
    else if (event.key === 'Enter') {
      const match = list[active]
      if (match) { event.preventDefault(); onPick(match); setOpen(false) }
    } else if (event.key === 'Escape') {
      event.preventDefault() // closes the list, not the whole drawer
      setOpen(false)
    }
  }

  return (
    <div className="adm-field adm-lookup">
      <label htmlFor={`${ids}-input`}>{t('quick.phone')}</label>
      <input
        id={`${ids}-input`}
        type="text"
        inputMode="tel"
        autoComplete="off"
        data-autofocus
        role="combobox"
        aria-autocomplete="list"
        aria-expanded={expanded}
        aria-controls={`${ids}-list`}
        aria-activedescendant={expanded ? `${ids}-option-${active}` : undefined}
        value={value}
        onChange={(e) => { onChange(e.target.value); setOpen(true); setActive(0) }}
        onKeyDown={onKeyDown}
        onBlur={() => { setTimeout(() => { setOpen(false) }, 150) }}
        {...inputProps}
        // The hint is read out too (walk-ins: the number is optional), then the error if there is one.
        aria-describedby={[`${ids}-hint`, inputProps['aria-describedby']].filter(Boolean).join(' ')}
      />
      <span id={`${ids}-hint`} className="adm-hint">{hint}</span>
      {error}
      <ul id={`${ids}-list`} role="listbox" aria-label={t('quick.matches')} className="adm-lookup__list" hidden={!expanded}>
        {list.map((match, index) => (
          <li
            key={match.id}
            id={`${ids}-option-${index}`}
            role="option"
            aria-selected={index === active}
            className="adm-lookup__option"
            onMouseDown={(e) => { e.preventDefault(); onPick(match); setOpen(false) }}
          >
            <span>{match.name}</span>
            <span className="adm-muted">{match.phone}{match.noShowCount > 0 ? ` · ${match.noShowCount} × ${t('status.NoShow')}` : ''}</span>
          </li>
        ))}
      </ul>
    </div>
  )
}
