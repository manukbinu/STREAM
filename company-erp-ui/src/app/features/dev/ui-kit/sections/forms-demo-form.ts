import { Component, DestroyRef, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Button,
  Checkbox,
  FormModal,
  FormSection,
  FormSpan,
  RadioGroup,
  SegmentedControl,
  TextInput,
  Textarea,
  injectModal,
  type FormSaveResult,
  type RadioOption,
  type SegmentedOption,
} from '@erp/ui';

/** How saving ends in a demonstration: the first save is refused, or the feature gives a message only, or it works. */
export type DemoOutcome = 'works' | 'refuses-first' | 'fails';

export interface CompanyValue {
  readonly name: string;
  readonly code: string;
  readonly country: string;
  readonly currency: string;
  readonly status: string;
  readonly active: boolean;
  readonly address: string;
  readonly notes: string;
}

export interface DemoFormData {
  readonly outcome: DemoOutcome;
  readonly initial?: Partial<CompanyValue>;
  /** In a view: offers Edit. */
  readonly canEdit?: boolean;
  /** Names of the controls that survive Save and New. */
  readonly keep?: readonly string[];
  /** Fewer fields, for the small modal. */
  readonly compact?: boolean;
  /** It has an action that completes it while it is open, after which there is nothing to save, and one that takes that back. */
  readonly completes?: boolean;
  /** What the filled button says when it is not "Save". */
  readonly saveLabel?: string;
  /** What the opener is told: the demonstration says what happened. */
  readonly report: (what: string) => void;
}

const COUNTRIES: readonly SegmentedOption<string>[] = [
  { value: 'AE', label: 'UAE' },
  { value: 'IN', label: 'India' },
  { value: 'SG', label: 'Singapore' },
];

const STATUSES: readonly RadioOption<string>[] = [
  { value: 'active', label: 'Active', description: 'Can be used on new documents.' },
  { value: 'hold', label: 'On hold', description: 'Stays on old documents, cannot be chosen on new ones.' },
  { value: 'closed', label: 'Closed', description: 'Kept for the record only.' },
];

/**
 * The content of the form-modal demonstrations in the UI kit: what a feature writes. One reactive form, its fields in sections, and
 * `erp-form-modal` round them, which does the rest. The demonstration says how saving ends (see `DemoOutcome`).
 */
@Component({
  selector: 'erp-kit-company-form',
  imports: [ReactiveFormsModule, Button, Checkbox, FormModal, FormSection, FormSpan, RadioGroup, SegmentedControl, TextInput, Textarea],
  templateUrl: './forms-demo-form.html',
})
export class KitCompanyForm {
  private readonly destroyRef = inject(DestroyRef);
  private readonly modal = injectModal<DemoFormData, CompanyValue>();
  protected readonly data = this.modal.data;
  protected readonly completed = signal(false);
  private attempts = 0;

  protected readonly countries = COUNTRIES;
  protected readonly statuses = STATUSES;
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(60)] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(8), Validators.pattern(/^[A-Za-z0-9]+$/)] }),
    country: new FormControl('AE', { nonNullable: true }),
    currency: new FormControl('AED', { nonNullable: true, validators: [Validators.required] }),
    status: new FormControl('active', { nonNullable: true }),
    active: new FormControl(true, { nonNullable: true }),
    address: new FormControl('', { nonNullable: true }),
    notes: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
  });

  constructor() {
    if (this.data.initial) {
      this.form.patchValue(this.data.initial);
    }
  }

  /** What a feature does: ask its API, and say how it ended. Here the "API" takes a moment and answers as the demonstration says. */
  protected readonly save = (value: CompanyValue): Promise<FormSaveResult<CompanyValue>> =>
    new Promise((resolve) => {
      const timer = setTimeout(() => resolve(this.answer(value)), 900);
      this.destroyRef.onDestroy(() => clearTimeout(timer));
    });

  protected onSaved(value: unknown): void {
    this.data.report(`saved "${(value as CompanyValue).name}"`);
  }

  protected onEdit(): void {
    this.data.report('Edit was pressed');
    this.modal.close(this.form.getRawValue());
  }

  private answer(value: CompanyValue): FormSaveResult<CompanyValue> {
    this.attempts++;
    if (this.data.outcome === 'fails') {
      return { ok: false, message: 'The company could not be saved because the server did not answer. Try again in a moment.' };
    }
    if (this.data.outcome === 'refuses-first' && this.attempts === 1) {
      return {
        ok: false,
        message: 'The company was not saved.',
        // `code` is a field of the form; `TaxNumber` is not (it is on another screen), so it goes in the alert above the fields.
        fieldErrors: { Code: [`The code ${value.code.toUpperCase()} is already used by another company.`], TaxNumber: ['The tax number is not registered.'] },
      };
    }
    return { ok: true, value };
  }
}
