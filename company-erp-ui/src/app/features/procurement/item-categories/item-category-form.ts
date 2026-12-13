import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { ItemCategoriesApi } from './item-categories-api';
import type { ItemCategory } from './item-category-models';

/** An item category: the name items are grouped under, such as Fasteners. */
@Component({
  selector: 'erp-item-category-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [successMessage]="successMessage" [canEdit]="canEdit()" (editRequested)="context.requestEdit()">
      <erp-form-section heading="Item category">
        <erp-text-input label="Name" formControlName="name" required maxlength="100" hint="Such as Fasteners." />
        <erp-switch label="Status" onText="Active" offText="Inactive" formControlName="isActive" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
export class ItemCategoryForm {
  private readonly api = inject(ItemCategoriesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<ItemCategory, ItemCategory>();

  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.itemCategory.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Item category added.' : 'Item category saved.';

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

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<ItemCategory>> => {
    const input = { name: value.name.trim(), isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'item_category.name_taken': 'name',
    });
  };
}
