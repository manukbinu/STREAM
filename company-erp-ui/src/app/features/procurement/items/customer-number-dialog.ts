import { Component, computed } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText } from '@erp/core/records';
import { FormGrid, FormModal, Select, TextInput, injectModal, type FormSaveResult, type SelectOption } from '@erp/ui';
import type { CustomerChoice, CustomerPartNumber } from './item-models';

/** What the dialog is opened with. */
export interface CustomerNumberDialogData {
  /** The row to change, or null for a new one. */
  readonly row: CustomerPartNumber | null;
  /** The customers that can be chosen. */
  readonly customers: readonly CustomerChoice[];
  /** The other rows of the table: a customer's number is given to an item once. */
  readonly others: readonly CustomerPartNumber[];
}

/** The number as the server compares it: without the spaces round it and between its words more than one, whatever its case. */
export const normalisedNumber = (number: string): string => number.trim().replace(/\s+/g, ' ').toUpperCase();

/** One row of the table of customers' part numbers. Its Save puts the row in the table; the item's own Save keeps it. */
@Component({
  selector: 'erp-customer-number-dialog',
  imports: [ReactiveFormsModule, FormGrid, FormModal, Select, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-select label="Customer" formControlName="customerId" [options]="customerOptions()" searchable />
        <erp-text-input label="Customer's part number" formControlName="materialNumber" required maxlength="100" autocomplete="off" />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class CustomerNumberDialog {
  private readonly data = injectModal<CustomerNumberDialogData>().data;

  protected readonly form = new FormGroup({
    customerId: new FormControl<number | null>(this.data.row?.customerId ?? null, { validators: [Validators.required] }),
    materialNumber: new FormControl(this.data.row?.materialNumber ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
  });

  /** The customers on offer, as "ID — name", and the one the row already has even if it is no longer offered. */
  protected readonly customerOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.data.customers.map((customer) => ({ value: customer.id, label: `${customer.code} — ${customer.name}` }));
    const held = this.data.row;
    return held !== null && !options.some((option) => option.value === held.customerId)
      ? [...options, { value: held.customerId, label: `${held.customerCode} — ${held.customerName}` }]
      : options;
  });

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerPartNumber>> => {
    const customerId = value.customerId as number;
    const materialNumber = value.materialNumber.trim().replace(/\s+/g, ' ');

    if (this.data.others.some((other) => other.customerId === customerId && normalisedNumber(other.materialNumber) === normalisedNumber(materialNumber))) {
      return Promise.resolve({ ok: false, fieldErrors: { materialNumber: ['This customer already has this part number for the item.'] } });
    }

    // The customer is shown by its ID and name, which come from the list it was chosen from, or from the row when it is one that is no longer offered.
    const held = this.data.row;
    const chosen = this.data.customers.find((candidate) => candidate.id === customerId);
    const customerCode = chosen?.code ?? held?.customerCode ?? '';
    const customerName = chosen?.name ?? held?.customerName ?? '';
    return Promise.resolve({ ok: true, value: { id: held?.customerId === customerId ? held.id : null, customerId, customerCode, customerName, materialNumber } });
  };
}
