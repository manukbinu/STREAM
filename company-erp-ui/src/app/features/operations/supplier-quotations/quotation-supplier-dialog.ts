import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '@erp/core';
import { ConfirmService, FormModal, Lookup, injectModal, type FormSaveResult, type LookupSearch } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { QuotationChoices } from './quotation-choices';
import type { QuotationDetail } from './quotation-models';
import { SUPPLIER_HAS_ONE, quotationRefusal } from './quotation-words';
import { QuotationsApi } from './quotations-api';

/** What the window is opened with. */
export interface QuotationSupplierDialogData {
  readonly quotationId: number;
  readonly rfqId: number;
  readonly rfqNumber: string;
}

/**
 * Says which supplier a quotation is from that came by mail and could not be told: nobody guesses it. A supplier that has a quotation for the RFQ already is asked about once more, because the
 * mails then move there and this one is gone; what the window closes with is then that other quotation.
 */
@Component({
  selector: 'erp-quotation-supplier-dialog',
  imports: [ReactiveFormsModule, FormModal, Lookup],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Choose">
      <erp-lookup
        label="Supplier"
        formControlName="supplierId"
        placeholder="Search by ID or name"
        icon="truck"
        [search]="find"
        [resolve]="name"
        [hint]="'The suppliers that were asked for ' + data.rfqNumber + ' come first.'"
      />
    </erp-form-modal>
  `,
})
export class QuotationSupplierDialog {
  private readonly api = inject(QuotationsApi);
  private readonly choices = inject(QuotationChoices);
  private readonly confirm = inject(ConfirmService);
  protected readonly data = injectModal<QuotationSupplierDialogData>().data;

  protected readonly form = new FormGroup({ supplierId: new FormControl<number | null>(null, { validators: [Validators.required] }) });
  protected readonly find: LookupSearch<number> = (term) => this.choices.findSuppliers(term, this.data.rfqId);
  protected readonly name = this.choices.supplierById;

  protected readonly save = async ({ supplierId }: { supplierId: number | null }): Promise<FormSaveResult<QuotationDetail>> => {
    const choose = async (merge: boolean): Promise<FormSaveResult<QuotationDetail>> => {
      try {
        return { ok: true, value: await firstValueFrom(this.api.chooseSupplier(this.data.quotationId, supplierId as number, merge)) };
      } catch (error) {
        const failure = ApiError.from(error);
        if (failure.code !== SUPPLIER_HAS_ONE || merge) {
          return Object.keys(failure.fieldErrors).length > 0 ? { ok: false, fieldErrors: failure.fieldErrors } : { ok: false, message: quotationRefusal(failure) };
        }

        const move = await this.confirm.ask({ title: 'Move the mails to its quotation?', message: failure.message, confirmLabel: 'Move the mails', cancelLabel: 'Choose another' });
        return move ? choose(true) : { ok: false, message: 'Nothing was changed. Choose another supplier, or move the mails.' };
      }
    };
    return choose(false);
  };
}
