import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, Textarea, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { RfqType } from './rfq-type-models';
import { RfqTypesApi } from './rfq-types-api';

/** An RFQ type: the kind an RFQ is, such as EOI or RFQ. */
@Component({
  selector: 'erp-rfq-type-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, Textarea, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [successMessage]="successMessage" [canEdit]="canEdit()" (editRequested)="context.requestEdit()">
      <erp-form-section heading="RFQ type">
        <erp-text-input label="Code" formControlName="code" required maxlength="20" autocomplete="off" hint="Letters, digits, hyphens or underscores, such as EOI." />
        <erp-text-input label="Name" formControlName="name" required maxlength="100" autocomplete="off" />
        <erp-textarea label="Description" formControlName="description" [rows]="3" [maxlength]="500" counter />
        <erp-switch label="Status" onText="Active" offText="Inactive" formControlName="isActive" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
export class RfqTypeForm {
  private readonly api = inject(RfqTypesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<RfqType, RfqType>();

  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.rfqType.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'RFQ type added.' : 'RFQ type saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(20), Validators.pattern(/^\s*[A-Za-z0-9_-]+\s*$/)] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ code: record.code, name: record.name, description: record.description ?? '', isActive: record.isActive });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqType>> => {
    const description = value.description.trim();
    const input = { code: value.code.trim(), name: value.name.trim(), description: description === '' ? null : description, isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'rfq_type.code_taken': 'code',
      'rfq_type.name_taken': 'name',
    });
  };
}
