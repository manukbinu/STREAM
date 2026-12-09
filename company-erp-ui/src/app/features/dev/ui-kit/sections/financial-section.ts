import { Component, afterNextRender, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { PERIOD_STATUSES, periodStatusPresentation } from '@erp/core';
import { Button, Card, CloseOutButton, ConfirmService, DatePicker, FormSection, LockButton, OpenButton, ReopenButton, StatusBadge, type ControlSize } from '@erp/ui';

/** How a demonstration date starts: what has already happened to it. */
interface Start {
  readonly required?: boolean;
  /** The person has been there already, so what is wrong shows. */
  readonly touched?: boolean;
  readonly disabled?: boolean;
  /** An error the server gave. */
  readonly server?: string;
}

interface DateCase {
  readonly label: string;
  readonly control: FormControl<string | null>;
  readonly hint?: string;
  readonly min?: string;
  readonly max?: string;
  readonly size?: ControlSize;
  readonly readonly?: boolean;
}

/**
 * The UI kit's cards for what Stage 5B added to the library: the date picker, the question that is answered in words, and the way a financial year
 * or period says where it stands. The page (ui-kit.html) only places it.
 *
 * Hover and the focus ring cannot be shown on a still page: press Tab to see the ring, and point at the calendar button to see its tint. The
 * fields marked invalid are real controls that were touched with an error, so what they show is what a form shows after a failed Save.
 */
@Component({
  selector: 'erp-kit-financial',
  imports: [ReactiveFormsModule, Button, Card, CloseOutButton, DatePicker, FormSection, LockButton, OpenButton, ReopenButton, StatusBadge],
  templateUrl: './financial-section.html',
  styleUrl: './financial-section.scss',
})
export class KitFinancialSection {
  private readonly confirm = inject(ConfirmService);

  /**
   * What the server said is put on a control after the form has bound it, as it is in a real form: the date picker checks its control as it is
   * bound, which would wipe an error set before.
   */
  private readonly serverErrors: [FormControl, string][] = [];

  constructor() {
    afterNextRender(() => {
      for (const [target, message] of this.serverErrors) {
        target.setErrors({ ...target.errors, server: message });
        target.markAsTouched();
      }
    });
  }

  private date(value: string | null, { required, touched, disabled, server }: Start = {}): FormControl<string | null> {
    const created = new FormControl<string | null>(value, { validators: required ? [Validators.required] : [] });
    if (server) {
      this.serverErrors.push([created as FormControl, server]);
    }
    if (touched) {
      created.markAsTouched();
    }
    if (disabled) {
      created.disable();
    }
    return created;
  }

  // --- date picker ---
  protected readonly dateStates: readonly DateCase[] = [
    { label: 'Start date', control: this.date(null), hint: 'The first day of the year.' },
    { label: 'Start date, chosen', control: this.date('2026-01-01') },
    { label: 'Start date, required', control: this.date(null, { required: true }), hint: 'Required: the mark is not read out, the word is.' },
    { label: 'Start date, left empty', control: this.date(null, { required: true, touched: true }) },
    { label: 'Inside its limits', control: this.date('2026-06-15'), min: '2026-01-01', max: '2026-12-31', hint: 'Between 1 Jan and 31 Dec 2026.' },
    { label: 'Outside its limits', control: this.date('2027-02-01', { touched: true }), min: '2026-01-01', max: '2026-12-31' },
    { label: 'Before its earliest date', control: this.date('2025-12-31', { touched: true }), min: '2026-01-01' },
    { label: 'Refused by the server', control: this.date('2026-03-01', { server: 'Another year already covers these dates.' }) },
    { label: 'Disabled', control: this.date('2026-01-01', { disabled: true }) },
    { label: 'Read-only', control: this.date('2026-12-31'), readonly: true },
    { label: 'Read-only, nothing chosen', control: this.date(null), readonly: true },
  ];
  protected readonly dateSizes: readonly DateCase[] = [
    { label: 'Small', control: this.date('2026-01-01'), size: 'sm' },
    { label: 'Medium', control: this.date('2026-01-01'), size: 'md' },
    { label: 'Large', control: this.date('2026-01-01'), size: 'lg' },
  ];

  /** Two dates of one form: the end cannot come before the start, whichever of them is changed. */
  protected readonly pairStart = this.date('2026-04-01');
  protected readonly pairEnd = this.date('2026-04-30');
  protected readonly pairStartValue = toSignal(this.pairStart.valueChanges, { initialValue: this.pairStart.value });

  // --- the question that is answered in words ---
  protected readonly reasonResult = signal('Nothing asked yet.');

  protected async askReason(name: string, minLength?: number): Promise<void> {
    const reason = await this.confirm.askReason({
      title: 'Reopen 2026?',
      message: 'Reopening lets people post in 2026 again. Say why it is being reopened: the reason is kept in the activity log.',
      label: 'Reason',
      confirmLabel: 'Reopen',
      minLength,
      maxLength: minLength === undefined ? undefined : 200,
    });
    this.reasonResult.set(reason === null ? `${name}: cancelled, nothing reopened.` : `${name}: the reason was "${reason}".`);
  }

  // --- where a year or period stands ---
  protected readonly statuses = PERIOD_STATUSES.map(periodStatusPresentation);
}
