import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, Textarea, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

/** A supplier category: the kind of supplier, such as Manufacturer or Stockist. */
@Component({
  selector: 'erp-supplier-category-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, Textarea, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [successMessage]="successMessage" [canEdit]="canEdit()" (editRequested)="context.requestEdit()">
      <erp-form-section heading="supplier category">
        <erp-text-input label="Code" formControlName="code" required maxlength="20" autocomplete="off" hint="Letters, digits, hyphens or underscores, such as STOCKIST." />
        <erp-text-input label="Name" formControlName="name" required maxlength="100" autocomplete="off" />
        <erp-textarea label="Remarks" formControlName="remarks" [rows]="3" [maxlength]="500" counter />
        <erp-switch label="Status" onText="Active" offText="Inactive" formControlName="isActive" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
export class SupplierCategoryForm {
  private readonly api = inject(SupplierCategoriesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<SupplierCategory, SupplierCategory>();

  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.supplierCategory.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'supplier category added.' : 'supplier category saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(20), Validators.pattern(/^\s*[A-Za-z0-9_-]+\s*$/)] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ code: record.code, name: record.name, remarks: record.remarks ?? '', isActive: record.isActive });
      if (record.code.trim().toUpperCase() === 'MANUFACTURER') {
        this.form.controls.isActive.disable();
      }
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<SupplierCategory>> => {
    const remarks = value.remarks.trim();
    const input = { code: value.code.trim(), name: value.name.trim(), remarks: remarks === '' ? null : remarks, isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'supplier_category.code_taken': 'code',
      'supplier_category.name_taken': 'name',
    });
  };
}
