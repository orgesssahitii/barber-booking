import type { FieldError } from './settingsRules'

/** aria attributes for an input with a possible error message (FieldErrorText with the same id). */
export function fieldProps(errorId: string, error: FieldError | undefined) {
  return error
    ? { 'aria-invalid': true as const, 'aria-describedby': errorId }
    : {}
}
