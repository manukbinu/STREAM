import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { DocumentType } from './document-type-models';
import { DocumentTypesApi } from './document-types-api';

/** A document type: the name a document is filed under, such as Trade licence. */
@Component({
  selector: 'erp-document-type-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [successMessage]="successMessage" [canEdit]="canEdit()" (editRequested)="context.requestEdit()">
      <erp-form-section heading="Document type">
        <erp-text-input label="Name" formControlName="name" required maxlength="100" hint="Such as Trade licence." />
        <erp-switch label="Status" onText="Active" offText="Inactive" formControlName="isActive" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
export class DocumentTypeForm {
  private readonly api = inject(DocumentTypesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<DocumentType, DocumentType>();

  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.documentType.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Document type added.' : 'Document type saved.';

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ name: record.name, isActive: record.isActive });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<DocumentType>> => {
    const input = { name: value.name.trim(), isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'document_type.name_taken': 'name',
    });
  };
}
