import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, FormSpan, PERMISSION_CHECKER, RadioGroup, Switch, TextInput, Textarea, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { TermsApi } from './terms-api';
import { TERMS_AUDIENCES, type Terms, type TermsAudience } from './terms-models';

/** A set of terms and conditions: what it is called, who it is for, and its wording. */
@Component({
  selector: 'erp-terms-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, FormSpan, RadioGroup, Switch, TextInput, Textarea],
  templateUrl: './terms-form.html',
})
export class TermsForm {
  private readonly api = inject(TermsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<Terms, Terms>();

  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.terms.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Terms added.' : 'Terms saved.';
  protected readonly audiences = TERMS_AUDIENCES;

  protected readonly form = new FormGroup({
    title: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    appliesTo: new FormControl<TermsAudience>('customer', { nonNullable: true }),
    body: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(10_000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ title: record.title, appliesTo: record.appliesTo, body: record.body, isActive: record.isActive });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<Terms>> => {
    const input = { title: value.title.trim(), appliesTo: value.appliesTo, body: value.body.trim(), isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'terms.title_taken': 'title',
    });
  };
}
