import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import { DatePicker, FileUpload, FormGrid, FormModal, FormSpan, TextInput, type FormSaveResult } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { fileRefusal } from '../record-parts/file-refusal';
import { filled } from '../record-parts/form-parts';
import { BID_FILE_ACCEPT, BID_FILE_HINT } from '../rfqs/rfq-bid-models';
import { MAX_ORDER_NUMBER, type FinaliseProposalInput } from './proposal-models';
import { ProposalsApi } from './proposals-api';

/** The customer's order, as far as there is one: everything may be left empty. */
export type CustomerOrder = Omit<FinaliseProposalInput, 'version'>;

/** Asks for the customer's order when a proposal is finalised, and closes with it. The file is sent when the window is saved; the proposal's own window does the rest. */
@Component({
  selector: 'erp-proposal-finalise-dialog',
  imports: [ReactiveFormsModule, DatePicker, FileUpload, FormGrid, FormModal, FormSpan, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Finalise">
      <p class="part">
        The customer accepted it. The price comparison, the cost sheet and the proposal are locked together, and only somebody who may reopen proposals can open them again. If there is an order already, enter it here.
      </p>
      <erp-form-grid>
        <erp-text-input label="Customer's order number" formControlName="customerOrderNumber" autocomplete="off" [maxlength]="maxNumber" />
        <erp-date-picker label="Order date" formControlName="customerOrderDate" />
        <erp-file-upload erpFormSpan="full" label="The order as a file" formControlName="file" [accept]="accept" [hint]="hint" />
      </erp-form-grid>
    </erp-form-modal>
  `,
  styles: `
    .part {
      margin: 0 0 var(--erp-space-4);
    }
  `,
})
export class ProposalFinaliseDialog {
  private readonly api = inject(ProposalsApi);
  protected readonly maxNumber = MAX_ORDER_NUMBER;
  protected readonly accept = BID_FILE_ACCEPT;
  protected readonly hint = BID_FILE_HINT;

  protected readonly form = new FormGroup({
    customerOrderNumber: filled('', Validators.maxLength(MAX_ORDER_NUMBER)),
    customerOrderDate: new FormControl<string | null>(null),
    file: new FormControl<File | null>(null),
  });

  protected readonly save = async ({ customerOrderNumber, customerOrderDate, file }: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerOrder>> => {
    try {
      const fileId = file === null ? null : (await firstValueFrom(this.api.upload(file))).id;
      return { ok: true, value: { customerOrderNumber: textOrNull(customerOrderNumber), customerOrderDate, fileId } };
    } catch (error) {
      return { ok: false, fieldErrors: { file: [fileRefusal(error)] } };
    }
  };
}
