import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, Textarea, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { sayAboveTheForm } from '../record-parts/above-the-form';
import { isManufacturerCategory } from './manufacturer-category';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

/** What is said above the fields of the Manufacturer category: a read-only field shows no hint, so the reason its code cannot be typed is said for the whole section. */
const LOCKED_CODE_NOTE = 'The code of the Manufacturer category cannot be changed: it is what makes a supplier a manufacturer.';

/**
 * A supplier category: the kind of supplier, such as Manufacturer or Stockist. The Manufacturer category is the one that makes a supplier a manufacturer, so its code is shown and
 * not changed (the server refuses a change: `supplier_category.code_locked`), and it cannot be switched off.
 */
@Component({
  selector: 'erp-supplier-category-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, Textarea, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [successMessage]="successMessage" [canEdit]="canEdit()" (editRequested)="context.requestEdit()">
      <erp-form-section heading="supplier category" [description]="codeLocked ? lockedNote : undefined">
        <erp-text-input
          label="Code"
          formControlName="code"
          required
          maxlength="20"
          autocomplete="off"
          hint="Letters, digits, hyphens or underscores, such as STOCKIST."
          [readonly]="codeLocked"
        />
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
  /** Whether this is the Manufacturer category: its code is shown and not changed, and it stays active. */
  protected readonly codeLocked = this.context.record !== null && isManufacturerCategory(this.context.record);
  protected readonly lockedNote = LOCKED_CODE_NOTE;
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
      if (this.codeLocked) {
        this.form.controls.isActive.disable();
      }
    }
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<SupplierCategory>> => {
    const remarks = value.remarks.trim();
    const input = { code: value.code.trim(), name: value.name.trim(), remarks: remarks === '' ? null : remarks, isActive: value.isActive };

    const record = this.context.record;
    const result = await saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'supplier_category.code_taken': 'code',
      'supplier_category.code_locked': 'code',
      'supplier_category.name_taken': 'name',
    });
    // The code of the Manufacturer category is shown, not typed, and a field that is only read shows no message: what the server says of it is said above the form.
    return this.codeLocked ? sayAboveTheForm(result, ['code']) : result;
  };
}
