import { Component } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { DescriptionItem, DescriptionList, FormGrid, FormModal, FormSpan, TextInput, Textarea, injectModal, provideValidationMessages, type FormSaveResult } from '@erp/ui';
import { QUOTATION_MESSAGES, answerGroup, type AnswerTexts } from './quotation-answers';
import { MAX_COUNTRY, MAX_MANUFACTURER, MAX_PART_NUMBER, MAX_REMARKS, money, quantityOf, type QuotationLine } from './quotation-models';

/** What the window is opened with. */
export interface QuotationLineDialogData {
  readonly line: QuotationLine;
  /** The answers as they are in the table now, saved or not. */
  readonly answers: AnswerTexts;
  /** The currency the supplier was asked to quote in. */
  readonly currency: string | null;
}

/**
 * Everything a supplier answers about one item, in one window: the price, the currency and the days that are in the table too, and what has no room there (the country, the make, its part
 * number, the remarks). Its Save puts them in the table; the quotation's own Save keeps them.
 */
@Component({
  selector: 'erp-quotation-line-dialog',
  imports: [ReactiveFormsModule, DescriptionItem, DescriptionList, FormGrid, FormModal, FormSpan, TextInput, Textarea],
  providers: [provideValidationMessages(QUOTATION_MESSAGES)],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the table">
      <erp-description-list class="asked">
        <erp-description-item label="Item" [value]="line.description" multiline />
        <erp-description-item label="Quantity" [value]="quantity" />
        @if (line.specification; as specification) {
          <erp-description-item label="Specification" [value]="specification" multiline />
        }
        @if (previous; as was) {
          <erp-description-item label="Price before" [value]="was" />
        }
      </erp-description-list>

      <erp-form-grid>
        <erp-text-input label="Unit price" formControlName="unitPrice" inputmode="decimal" autocomplete="off" />
        <erp-text-input label="Currency" formControlName="currency" maxlength="3" autocomplete="off" hint="Three letters, such as USD" />
        <erp-text-input label="Delivery (days)" formControlName="deliveryDays" inputmode="numeric" maxlength="4" autocomplete="off" />
        <erp-text-input label="Country of origin" formControlName="countryOfOrigin" [maxlength]="maxCountry" autocomplete="off" />
        <erp-text-input label="Manufacturer offered" formControlName="offeredManufacturer" [maxlength]="maxManufacturer" autocomplete="off" />
        <erp-text-input label="Part number offered" formControlName="offeredPartNumber" [maxlength]="maxPartNumber" autocomplete="off" />
        <erp-textarea label="Remarks" formControlName="remarks" [rows]="3" [maxlength]="maxRemarks" counter erpFormSpan="full" />
      </erp-form-grid>
    </erp-form-modal>
  `,
  styles: `
    .asked {
      display: block;
      margin-block-end: var(--erp-space-4);
    }
  `,
})
export class QuotationLineDialog {
  private readonly data = injectModal<QuotationLineDialogData>().data;
  protected readonly line = this.data.line;
  protected readonly quantity = quantityOf(this.line);
  protected readonly previous = this.line.previousUnitPrice === null ? null : money(this.line.previousUnitPrice, this.line.previousCurrency);
  protected readonly form = answerGroup(this.data.answers, this.data.currency);

  protected readonly maxCountry = MAX_COUNTRY;
  protected readonly maxManufacturer = MAX_MANUFACTURER;
  protected readonly maxPartNumber = MAX_PART_NUMBER;
  protected readonly maxRemarks = MAX_REMARKS;

  protected readonly save = (value: AnswerTexts): Promise<FormSaveResult<AnswerTexts>> => Promise.resolve({ ok: true, value });
}
