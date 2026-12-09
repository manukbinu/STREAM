import { Component, DestroyRef, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { formatDate, isDateOnly, isWithin, type DateOnly } from './dates';

/** A limit that is not a date is no limit: `min="soon"` must not stop a person choosing a day. */
const asLimit = (value: unknown): DateOnly | null => (isDateOnly(value) ? value : null);

/**
 * A calendar date: an inset well with the browser's own date field in it (docs/adr/0014: inset means "type here").
 *
 * ```html
 * <erp-date-picker label="Start date" required formControlName="startDate" />
 * <erp-date-picker label="End date" [min]="startDate()" formControlName="endDate" hint="The last day of the year." />
 * ```
 *
 * It is a form control on `ErpControl`, like the text input, and what it holds is a **`yyyy-MM-dd` string or `null`**: a day, with no time and no
 * time zone (see `dates.ts`), which is what the API sends and takes. The field itself is a native `<input type="date">`, so the keyboard, the
 * calendar that opens from its button and the order of day, month and year are the browser's and the person's own, in the theme's colours
 * (`color-scheme` follows the theme).
 *
 *  - **What is wrong.** A date the browser cannot make a value of (a day with no month, yet) is `null` with the error `date` ("Enter a valid
 *    date."); a date before `min` or after `max` is the error `dateRange` ("Choose a date from 1 Jan 2026 to 31 Dec 2026."). Both come from
 *    the validation message registry, so a screen can word them differently, and both make the form invalid, so Save is refused until they are
 *    put right. The control adds this check to the form control it is bound to (and takes it away when it goes), so `[min]` and `[max]` are all a
 *    screen has to say. A limit that moves checks the date again.
 *  - **Required, disabled, read-only.** As the text input: `required` marks the field (a form's `Validators.required` does too), a disabled form
 *    control switches it off, and `readonly` (or a modal that shows a record) shows the date flat, written in full: "1 January 2026".
 *  - **Native limits.** `min` and `max` also go to the field, so the calendar greys out what cannot be chosen; a date typed outside them is still
 *    taken, and is what `dateRange` is for.
 */
@Component({
  selector: 'erp-date-picker',
  imports: [FormField, FieldValue],
  templateUrl: './date-picker.html',
  styleUrl: './date-picker.scss',
})
export class DatePicker extends ErpControl<DateOnly> {
  /** The earliest date that may be chosen, as `yyyy-MM-dd`; anything else is no limit. */
  readonly min = input<DateOnly | null, unknown>(null, { transform: asLimit });
  /** The latest date that may be chosen. */
  readonly max = input<DateOnly | null, unknown>(null, { transform: asLimit });

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  /** The person has typed part of a date, or something that is not one: the value is nothing, and the field says why. */
  private readonly unreadable = signal(false);
  /** The form control this one has put its check on. */
  private attached: AbstractControl | null = null;

  /** The date in full, for a read-only field. */
  protected readonly readonlyText = computed(() => {
    const value = this.value();
    return isDateOnly(value) ? formatDate(value, 'long') : '';
  });
  /** Nothing chosen and nothing half-typed: the field is muted, as a placeholder would be. */
  protected readonly empty = computed(() => this.value() === null && !this.unreadable());
  protected readonly fieldName = computed(() => {
    const name = this.ngControl?.name;
    return typeof name === 'string' ? name : null;
  });

  /** What this control asks of the form control it is bound to: a real date, between `min` and `max`. */
  private readonly check: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
    if (this.unreadable()) {
      return { date: true };
    }

    const value: unknown = control.value;
    if (value === null || value === undefined || value === '') {
      return null;
    }
    if (!isDateOnly(value)) {
      return { date: true };
    }

    const min = this.min();
    const max = this.max();
    return isWithin(value, min, max) ? null : { dateRange: { min, max, actual: value } };
  };

  constructor() {
    super();

    // A limit that moves (the end of a period cannot come before its start) puts the date to the test again.
    effect(() => {
      this.min();
      this.max();
      untracked(() => this.attached?.updateValueAndValidity());
    });

    // The field shows what the model holds, unless that is nothing while the person is half-way through a date: writing "nothing" over it would
    // wipe what they have typed so far.
    effect(() => {
      const field = this.field()?.nativeElement;
      const wanted = this.value() ?? '';
      if (field !== undefined && field.value !== wanted && !(wanted === '' && field.validity.badInput)) {
        field.value = wanted;
      }
    });

    inject(DestroyRef).onDestroy(() => {
      if (this.attached !== null) {
        this.attached.removeValidators(this.check);
        this.attached.updateValueAndValidity({ emitEvent: false });
      }
    });
  }

  /** A date that is half typed is not missing, so "required" is not said beside "Enter a valid date.". */
  protected override visibleErrors(errors: ValidationErrors | null): ValidationErrors | null {
    if (errors === null || !this.unreadable() || !Object.hasOwn(errors, 'required')) {
      return errors;
    }

    const rest = { ...errors };
    delete rest['required'];
    return rest;
  }

  /** Puts the check on the form control the first time it is there (the form directive wires it after the constructor), and again if it is another one. */
  override ngAfterContentChecked(): void {
    super.ngAfterContentChecked();

    const control = this.ngControl?.control ?? null;
    if (control !== this.attached) {
      this.attached?.removeValidators(this.check);
      this.attached = control;
      control?.addValidators(this.check);
      control?.updateValueAndValidity();
    }
  }

  /** The form sets the value: it wins over anything half-typed, which is what `reset()` is for. */
  override writeValue(value: DateOnly | null): void {
    this.unreadable.set(false);
    super.writeValue(value);

    const field = this.field()?.nativeElement;
    if (field !== undefined) {
      field.value = value ?? '';
    }
  }

  protected onInput(event: Event): void {
    if (!this.isDisabled() && !this.isReadonly()) {
      this.read(event.target as HTMLInputElement);
    }
  }

  protected onBlur(): void {
    const field = this.field()?.nativeElement;
    // A half-typed date makes no event of its own (it was nothing and it is still nothing), so leaving is where it is noticed.
    if (field !== undefined && !this.isDisabled() && !this.isReadonly()) {
      this.read(field);
    }
    this.touch();
  }

  /** Takes what the field holds: a date, nothing, or something it cannot make a date of. */
  private read(field: HTMLInputElement): void {
    const raw = field.value;
    const next = isDateOnly(raw) ? raw : null;
    // An empty value is either an empty field or one that is half-typed; the browser knows which. Anything else that is not a date is a year with too many digits.
    const unreadable = raw === '' ? field.validity.badInput : next === null;

    const changed = unreadable !== this.unreadable();
    this.unreadable.set(unreadable);
    if (next !== this.value()) {
      this.commit(next);
    } else if (changed) {
      this.attached?.updateValueAndValidity();
    }
  }
}
