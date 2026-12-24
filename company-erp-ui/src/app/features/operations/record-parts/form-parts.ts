import { FormControl, type AbstractControl, type FormRecord, type ValidatorFn } from '@angular/forms';

/** A control that always holds a value: one that is reset holds its first value again, and never null. */
export const filled = <T>(value: T, ...validators: ValidatorFn[]): FormControl<T> => new FormControl<T>(value, { nonNullable: true, validators });

/** Gives everything that is there a control of its own in the record of controls, and takes out what is no longer there. What is in it already stays as it is. */
export function keepInStep<T, C extends AbstractControl>(record: FormRecord<C>, there: ReadonlyMap<string, T>, make: (one: T) => C): void {
  for (const name of Object.keys(record.controls)) {
    if (!there.has(name)) {
      record.removeControl(name, { emitEvent: false });
    }
  }
  for (const [name, one] of there) {
    if (!(name in record.controls)) {
      record.addControl(name, make(one), { emitEvent: false });
    }
  }
}
