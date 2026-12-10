import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** The confirmation must be the same as the field it confirms. */
export const sameAs =
  (otherName: string): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null =>
    control.parent?.get(otherName)?.value === control.value ? null : { mismatch: true };
