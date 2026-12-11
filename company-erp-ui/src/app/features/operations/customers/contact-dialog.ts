import { Component } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, textOrNull, trimmed } from '@erp/core/records';
import { FormGrid, FormModal, TextInput, injectModal, type FormSaveResult } from '@erp/ui';
import type { CustomerContact } from './customer-models';

/** What the dialog is opened with: the contact to change, or null for a new one. */
export interface ContactDialogData {
  readonly contact: CustomerContact | null;
}

/** One row of the point-of-contact table. Its Save puts the row in the table; the customer's own Save keeps it. */
@Component({
  selector: 'erp-contact-dialog',
  imports: [ReactiveFormsModule, FormGrid, FormModal, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-text-input label="Name" formControlName="name" required maxlength="200" />
        <erp-text-input label="Number" type="tel" formControlName="number" maxlength="40" />
        <erp-text-input label="Designation" formControlName="designation" maxlength="100" />
        <erp-text-input label="Email" type="email" formControlName="email" maxlength="254" autocomplete="off" />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class ContactDialog {
  private readonly data = injectModal<ContactDialogData>().data;

  protected readonly form = new FormGroup({
    name: new FormControl(this.data.contact?.name ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    number: new FormControl(this.data.contact?.number ?? '', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    designation: new FormControl(this.data.contact?.designation ?? '', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    email: new FormControl(this.data.contact?.email ?? '', { nonNullable: true, validators: [trimmed(Validators.email), Validators.maxLength(254)] }),
  });

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerContact>> =>
    Promise.resolve({
      ok: true,
      value: {
        id: this.data.contact?.id ?? null,
        name: value.name.trim(),
        number: textOrNull(value.number),
        designation: textOrNull(value.designation),
        email: textOrNull(value.email),
      },
    });
}
