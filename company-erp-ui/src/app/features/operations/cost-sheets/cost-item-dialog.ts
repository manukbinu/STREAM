import { Component, computed, type Signal } from '@angular/core';
import { FormArray, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { Card, DescriptionItem, DescriptionList, FormGrid, FormModal, TextInput, injectModal, provideValidationMessages, type FormSaveResult } from '@erp/ui';
import { amountWords, quantityWords } from '../price-comparisons/comparison-models';
import { filled } from '../record-parts/form-parts';
import { supplierLabel } from '../record-parts/supplier-name';
import { ChargeFields } from './charge-fields';
import { chargesOf, lineOfCharge, type ChargeLine } from './charge-lines';
import { ChargeList } from './charge-list';
import type { OfferedChargeTypes } from './charge-type-choices';
import { COST_MESSAGES, percentText, percentage, type ItemTerms } from './cost-decisions';
import { parsePercent, percentWords, type CostFigures, type CostItem } from './cost-sheet-models';

/** What the window is opened with: the item, and what is set for it now, saved or not. */
export interface CostItemData {
  readonly item: CostItem;
  readonly terms: ItemTerms;
  readonly sheet: Pick<CostFigures, 'currency' | 'decimals' | 'profitPercent'>;
  readonly chargeTypes: Signal<OfferedChargeTypes | undefined>;
}

/**
 * The charges and the profit of one item: the ones it has for itself, on top of its share of the charges for the whole RFQ. Its Save puts them in the table, where they are worked out; the cost
 * sheet's own Save keeps them. Opened to look, it says what they are and what they come to.
 */
@Component({
  selector: 'erp-cost-item-dialog',
  imports: [ReactiveFormsModule, Card, ChargeFields, ChargeList, DescriptionItem, DescriptionList, FormGrid, FormModal, TextInput],
  providers: [provideValidationMessages(COST_MESSAGES)],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the table">
      <erp-description-list class="part" columns="fit">
        <erp-description-item [label]="'Item ' + item.number" [value]="item.description" multiline />
        <erp-description-item label="Quantity" [value]="quantity" />
        @if (supplier) {
          <erp-description-item label="Supplier" [value]="supplier" />
          <erp-description-item label="Cost" [value]="money(item.cost)" />
          <erp-description-item label="Share of the charges for the whole RFQ" [value]="money(item.sharedCharges)" />
        }
        @if (viewing) {
          <erp-description-item label="Profit" [value]="profit" />
        }
      </erp-description-list>
      @if (viewing) {
        <erp-card [heading]="heading" [headingLevel]="3" variant="flat" padding="none">
          <erp-charge-list [label]="heading" [charges]="item.ownCharges" [currency]="sheet.currency" [decimals]="sheet.decimals" none="No charges for this item alone." />
        </erp-card>
      } @else {
        <erp-charge-fields
          class="part"
          [heading]="heading"
          explained="They come on top of its share of the charges for the whole RFQ."
          none="No charges for this item alone."
          [lines]="form.controls.charges"
          [offered]="chargeTypes()"
          [known]="item.ownCharges"
          [currency]="sheet.currency"
        />
        <erp-form-grid columns="2">
          <erp-text-input label="Profit for this item (%)" formControlName="profitPercent" inputmode="decimal" autocomplete="off" [placeholder]="sheetPercent" [hint]="hint" />
        </erp-form-grid>
      }
    </erp-form-modal>
  `,
  styles: `
    .part {
      display: block;
      margin-block-end: var(--erp-space-4);
    }
  `,
})
export class CostItemDialog {
  private readonly modal = injectModal<CostItemData, ItemTerms>();
  protected readonly item = this.modal.data.item;
  protected readonly sheet = this.modal.data.sheet;
  protected readonly chargeTypes = computed(() => this.modal.data.chargeTypes());
  protected readonly viewing = this.modal.mode === 'view';

  protected readonly heading = 'Charges for this item alone';
  protected readonly quantity = quantityWords(this.item);
  protected readonly supplier = this.item.supplierCode === null ? null : supplierLabel({ code: this.item.supplierCode, name: this.item.supplierName });
  protected readonly profit =
    this.item.profitPercent === null ? null : `${percentWords(this.item.profitPercent)}${this.item.ownProfitPercent === null ? ', as in the cost sheet' : ', set for this item'}`;
  protected readonly sheetPercent = percentText(this.sheet.profitPercent);
  protected readonly hint = this.sheet.profitPercent === null ? 'Left empty, it takes the profit of the cost sheet.' : `Left empty, it takes the ${percentWords(this.sheet.profitPercent)} of the cost sheet.`;

  protected readonly form = new FormGroup({
    charges: new FormArray<ChargeLine>(this.modal.data.terms.charges.map((charge) => lineOfCharge(charge, this.sheet.currency))),
    profitPercent: filled(percentText(this.modal.data.terms.profitPercent), percentage),
  });

  protected money(amount: number | null): string | null {
    return amount === null ? null : `${this.sheet.currency ?? ''} ${amountWords(amount, this.sheet.decimals)}`.trim();
  }

  protected readonly save = (): Promise<FormSaveResult<ItemTerms>> => {
    const { charges, profitPercent } = this.form.controls;
    return Promise.resolve({ ok: true, value: { profitPercent: parsePercent(profitPercent.value), charges: chargesOf(charges).inputs } });
  };
}
