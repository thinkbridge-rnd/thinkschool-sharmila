import { HttpErrorResponse } from '@angular/common/http';
import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Required text with a maximum length, checked the same way as Quote.Create in the API:
 * trim first, then count. Angular's own Validators.required accepts "   " and
 * Validators.maxLength counts the outer spaces, so both would disagree with the API.
 */
export function trimmedText(maxLength?: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const length = String(control.value ?? '').trim().length;

    if (length === 0) {
      return { required: true };
    }
    if (maxLength !== undefined && length > maxLength) {
      return { tooLong: { max: maxLength, actual: length } };
    }
    return null;
  };
}

/** The message for a field, or null while the user has not touched it (or it is valid). */
export function fieldError(control: AbstractControl, label: string): string | null {
  if (!control.touched || !control.errors) {
    return null;
  }

  const errors = control.errors;
  if (errors['server']) {
    return errors['server'] as string;
  }
  if (errors['tooLong']) {
    const { max, actual } = errors['tooLong'] as { max: number; actual: number };
    return `${label} must be at most ${max} characters. It has ${actual} now.`;
  }
  return `${label} is required.`;
}

/**
 * Puts the messages of a 400 ({ errors: { author: ["..."] } }) on the matching fields.
 * Returns false when no field matched, so the caller can show a general message instead.
 * Angular removes the 'server' error by itself when the user edits the field;
 * clearServerErrors() removes the ones that are left before the next submit.
 */
export function applyServerErrors(form: FormGroup, error: HttpErrorResponse): boolean {
  const errors = (error.error as { errors?: Record<string, string[]> } | null)?.errors;
  if (error.status !== 400 || !errors) {
    return false;
  }

  let matched = false;
  for (const [field, messages] of Object.entries(errors)) {
    const control = form.get(field);
    if (control && messages.length > 0) {
      control.setErrors({ server: messages[0] });
      control.markAsTouched();
      matched = true;
    }
  }
  return matched;
}

/**
 * Runs our own validators again, which drops old 'server' errors. Without this, a 400 on one
 * field would keep the form invalid, and the next submit would never reach the API unless the
 * user happened to edit that same field.
 */
export function clearServerErrors(form: FormGroup): void {
  for (const control of Object.values(form.controls)) {
    control.updateValueAndValidity();
  }
}
