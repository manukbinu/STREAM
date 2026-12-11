import { Validators, type AbstractControl, type ValidatorFn } from '@angular/forms';

/**
 * Runs a validator on the text without the spaces around it, which is how the server reads it: a code pasted with a space after it is a
 * good code, and a name of nothing but spaces is no name.
 */
export const trimmed =
  (validator: ValidatorFn): ValidatorFn =>
  (control: AbstractControl) =>
    validator({ value: typeof control.value === 'string' ? control.value.trim() : control.value } as AbstractControl);

/** Required, where spaces alone are nothing. */
export const requiredText: ValidatorFn = trimmed(Validators.required);
