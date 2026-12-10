import { Component, DestroyRef, ElementRef, booleanAttribute, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { Button } from '../../components/button/button';
import { fillText } from '../../data/format';
import { localDate, formatDate, isDateOnly, rangeLabel, type DateOnly } from '../date-picker/dates';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { VALIDATION_MESSAGES, describeErrors } from '../validation/validation-messages';
import { NO_RANGE, isReversed, normalizeRange, presetIsActive, rangeErrors, rangePresets, sameRange, type DateRange, type RangePreset } from './date-range';

type End = 'from' | 'to';

/**
 * A stretch of calendar days: two date fields in the inset wells of the library ("From" and "To", the browser's own date fields, as the date picker
 * has) and a row of quick choices under them (Today, Last 7 days, Last 30 days, This month, Clear).
 *
 * ```html
 * <erp-date-range-picker label="Date range" formControlName="range" />
 * <erp-date-range-picker ariaLabel="Date range" [(value)]="range" />
 * ```
 *
 * It is a form control on `ErpControl`, like the date picker, and what it holds is **`{ from, to }`, each a `yyyy-MM-dd` string or `null`**: days, with
 * no time and no time zone (see `date-picker/dates.ts`). A range may be open at one end (everything since, everything until) or at both. It works
 * with `formControlName`, `[formControl]` and, with no form, `[(value)]`.
 *
 *  - **What is wrong.** A day that cannot be read (half typed, or not a day) is `null` with the error `date`; a first day after the last is the error
 *    `dateOrder`. Both come from the validation message registry, make the form invalid (so Save is refused), and mark the field or fields they are
 *    about, with the message under the control. With a form, the messages show once the person has left the field or the form is saved, as the other
 *    controls do; with none, a range the wrong way round is said at once and an unreadable day once the person has left it.
 *  - **Quick choices.** Each is a toggle that says whether the range is its own (`aria-pressed`); pressing the one that is on puts the range back to
 *    nothing, and so does Clear. They count from `today` (default: the person's own today), and the last 7 days are 7 days, today included.
 *  - **Keyboard and screen readers.** The two fields are real date fields with the words "From" and "To" as their labels, in a group that is named by the
 *    label (or by `ariaLabel`, or, with neither, "Date range"). The quick choices are buttons in a group of their own. What is wrong is read as it appears.
 *  - **Read-only** (or in a modal that shows a record), it is the range in words, flat. `reserve="false"` gives up the line under the control, for a
 *    control in a row of filters; `presets="false"` leaves out the quick choices.
 */
@Component({
  selector: 'erp-date-range-picker',
  imports: [Button, FieldValue, FormField],
  templateUrl: './date-range-picker.html',
  styleUrl: './date-range-picker.scss',
})
export class DateRangePicker extends ErpControl<DateRange> {
  private readonly validationMessages = inject(VALIDATION_MESSAGES);

  /** What day it is, `yyyy-MM-dd`, for the quick choices. Default: the person's own today. */
  readonly today = input<DateOnly | null>(null);
  /** Shows the quick choices under the two days. */
  readonly presets = input(true, { transform: booleanAttribute });
  /** Keeps the line under the control for a message even when there is nothing to say (the default). Leave it off for a row of filters. */
  readonly reserve = input(true, { transform: booleanAttribute });

  private readonly fromField = viewChild<ElementRef<HTMLInputElement>>('fromField');
  private readonly toField = viewChild<ElementRef<HTMLInputElement>>('toField');

  /** The ids of the two native fields, which their words point at. */
  protected readonly fromId = `${this.id}-from`;
  protected readonly toId = `${this.id}-to`;

  /** The person has typed part of a day, or something that is not one: that end is nothing, and the field says why. */
  private readonly unreadableFrom = signal(false);
  private readonly unreadableTo = signal(false);
  /** The person has been in one of the fields and left it: for a control with no form to say it is touched. */
  private readonly left = signal(false);
  /** The form control this one has put its check on. */
  private attached: AbstractControl | null = null;

  /** What the control holds, as a range: a day that is not one is no day. */
  protected readonly range = computed(() => normalizeRange(this.value()));
  /** Nothing is chosen and nothing is half-typed: the field is muted, as a placeholder would be. */
  protected readonly fromEmpty = computed(() => this.range().from === null && !this.unreadableFrom());
  protected readonly toEmpty = computed(() => this.range().to === null && !this.unreadableTo());
  /** There is something to put back: a day, or part of one. */
  protected readonly canClear = computed(() => !this.fromEmpty() || !this.toEmpty());

  private readonly currentDay = computed(() => this.today() ?? localDate(new Date()));
  protected readonly choices = computed<readonly (RangePreset & { readonly active: boolean })[]>(() =>
    rangePresets(this.currentDay(), this.text).map((preset) => ({ ...preset, active: presetIsActive(preset, this.range()) })),
  );

  /** What is wrong with the range, as errors, whether or not there is a form to hold them. */
  private readonly ownErrors = computed<ValidationErrors | null>(() => rangeErrors(this.range(), { from: this.unreadableFrom(), to: this.unreadableTo() }));
  private readonly reversed = computed(() => isReversed(this.range()));

  /** What is said under the control. With a form, what it says is wrong once the person has been there or has saved; without one, as described above. */
  protected readonly messages = computed<readonly string[]>(() => {
    if (this.isReadonly()) {
      return [];
    }
    if (this.ngControl !== null) {
      return this.errorMessages();
    }

    const errors = this.ownErrors();
    return errors !== null && (this.left() || this.reversed()) ? describeErrors(errors, this.validationMessages, { label: this.label() ?? this.ariaLabel() }) : [];
  });

  protected readonly invalidFrom = computed(() => this.messages().length > 0 && (this.unreadableFrom() || this.reversed()));
  protected readonly invalidTo = computed(() => this.messages().length > 0 && (this.unreadableTo() || this.reversed()));
  protected readonly describedByIds = computed(() => (this.messages().length > 0 ? this.messageId : this.hint() ? this.hintId : null));

  /** The range in words, for a read-only field. */
  protected readonly readonlyText = computed(() => {
    const { from, to } = this.range();
    if (from !== null && to !== null) {
      return from === to ? formatDate(from, 'long') : rangeLabel(from, to);
    }
    if (from !== null) {
      return fillText(this.text.dateRangeFromOnly, { date: formatDate(from, 'long') });
    }
    return to !== null ? fillText(this.text.dateRangeUntilOnly, { date: formatDate(to, 'long') }) : '';
  });

  /** What this control asks of the form control it is bound to: days that are days, the first not after the last. */
  private readonly check: ValidatorFn = (control: AbstractControl): ValidationErrors | null =>
    rangeErrors(control.value, { from: this.unreadableFrom(), to: this.unreadableTo() });

  constructor() {
    super();

    // The fields show what the model holds, unless that is nothing while the person is half-way through a day: writing "nothing" over it would wipe
    // what they have typed so far.
    effect(() => {
      const { from, to } = this.range();
      const fields: readonly [HTMLInputElement | undefined, DateOnly | null][] = [
        [this.fromField()?.nativeElement, from],
        [this.toField()?.nativeElement, to],
      ];
      for (const [field, day] of fields) {
        const wanted = day ?? '';
        if (field !== undefined && field.value !== wanted && !(wanted === '' && field.validity.badInput)) {
          field.value = wanted;
        }
      }
    });

    // The flags of the fields are read by the check, so the form is told to look again when one changes (the form is not told by a value that did not change).
    effect(() => {
      this.unreadableFrom();
      this.unreadableTo();
      untracked(() => this.attached?.updateValueAndValidity());
    });

    inject(DestroyRef).onDestroy(() => {
      if (this.attached !== null) {
        this.attached.removeValidators(this.check);
        this.attached.updateValueAndValidity({ emitEvent: false });
      }
    });
  }

  /** A control that knows its name always: its own default is there when neither a label nor a name is given. */
  protected override isNamed(): boolean {
    return true;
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
  override writeValue(value: DateRange | null): void {
    this.unreadableFrom.set(false);
    this.unreadableTo.set(false);
    this.left.set(false);
    super.writeValue(value);

    this.writeFields(normalizeRange(value));
  }

  protected onInput(end: End): void {
    if (!this.isDisabled() && !this.isReadonly()) {
      this.read(end);
    }
  }

  protected onBlur(end: End): void {
    // A half-typed day makes no event of its own (it was nothing and it is still nothing), so leaving is where it is noticed.
    if (!this.isDisabled() && !this.isReadonly()) {
      this.read(end);
    }
    this.left.set(true);
    this.touch();
  }

  /** A quick choice: its range, or nothing when it is the one that is on. */
  protected choose(choice: RangePreset): void {
    this.setRange(presetIsActive(choice, this.range()) ? NO_RANGE : choice.range);
  }

  protected clear(): void {
    this.setRange(NO_RANGE);
  }

  private setRange(next: DateRange): void {
    if (this.isDisabled() || this.isReadonly()) {
      return;
    }

    this.unreadableFrom.set(false);
    this.unreadableTo.set(false);
    // What is half-typed is wiped too: it is not in the range, so nothing would tell the fields.
    this.writeFields(next);
    if (!sameRange(next, this.range())) {
      this.commit(next);
    }
    this.touch();
  }

  /** Puts the days into the two native fields. */
  private writeFields({ from, to }: DateRange): void {
    const fromField = this.fromField()?.nativeElement;
    const toField = this.toField()?.nativeElement;
    if (fromField !== undefined) {
      fromField.value = from ?? '';
    }
    if (toField !== undefined) {
      toField.value = to ?? '';
    }
  }

  /** Takes what one of the fields holds: a day, nothing, or something it cannot make a day of. */
  private read(end: End): void {
    const field = (end === 'from' ? this.fromField() : this.toField())?.nativeElement;
    if (field === undefined) {
      return;
    }

    const raw = field.value;
    const next = isDateOnly(raw) ? raw : null;
    // An empty value is either an empty field or one that is half-typed; the browser knows which. Anything else that is not a day is a year with too many digits.
    (end === 'from' ? this.unreadableFrom : this.unreadableTo).set(raw === '' ? field.validity.badInput : next === null);

    const current = this.range();
    if (next !== current[end]) {
      this.commit({ ...current, [end]: next });
    }
  }
}
