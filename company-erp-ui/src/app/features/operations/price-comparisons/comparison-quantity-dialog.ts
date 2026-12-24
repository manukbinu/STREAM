import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { requiredText } from '@erp/core/records';
import { DescriptionItem, DescriptionList, FormGrid, FormModal, Select, TextInput, injectModal, provideValidationMessages, type FormSaveResult, type SelectOption } from '@erp/ui';
import { catchError, of } from 'rxjs';
import { RfqsApi } from '../rfqs/rfqs-api';
import type { UnitChoice } from '../rfqs/rfq-models';
import { quantity } from '../supplier-quotations/quotation-answers';
import { parseQuantity } from '../supplier-quotations/quotation-models';
import { COMPARISON_MESSAGES } from './comparison-decisions';
import type { ComparisonItem } from './comparison-models';

/** What the window is opened with: the item with the quantity and the unit it has now, saved or not. */
export interface ComparisonQuantityData {
  readonly item: ComparisonItem;
}

export interface ComparisonQuantity {
  readonly quantity: number;
  readonly unitId: number | null;
}

/**
 * Another quantity or unit for an item of a comparison. The RFQ stays as it was approved, and nothing is asked of the suppliers by it: a price for another unit cannot be compared, and that is said
 * at the price. Its Save puts them in the table; the comparison's own Save keeps them.
 */
@Component({
  selector: 'erp-comparison-quantity-dialog',
  imports: [ReactiveFormsModule, DescriptionItem, DescriptionList, FormGrid, FormModal, Select, TextInput],
  providers: [provideValidationMessages(COMPARISON_MESSAGES)],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the table">
      <erp-description-list class="item" columns="1">
        <erp-description-item [label]="'Item ' + item.number" [value]="item.description" multiline />
      </erp-description-list>
      <erp-form-grid columns="2">
        <erp-text-input label="Quantity" formControlName="quantity" inputmode="decimal" autocomplete="off" />
        <erp-select label="Unit" formControlName="unitId" searchable clearable [options]="units()" [loading]="loading()" [hint]="hint()" />
      </erp-form-grid>
    </erp-form-modal>
  `,
  styles: `
    .item {
      display: block;
      margin-block-end: var(--erp-space-4);
    }
  `,
})
export class ComparisonQuantityDialog {
  protected readonly item = injectModal<ComparisonQuantityData>().data.item;
  protected readonly form = new FormGroup({
    quantity: new FormControl(String(this.item.quantity), { nonNullable: true, validators: [requiredText, quantity] }),
    unitId: new FormControl(this.item.unitId),
  });

  private readonly failed = signal(false);
  private readonly offered = toSignal(
    inject(RfqsApi)
      .units()
      .pipe(
        catchError(() => {
          this.failed.set(true);
          return of<readonly UnitChoice[]>([]);
        }),
      ),
  );
  protected readonly loading = computed(() => this.offered() === undefined);
  protected readonly hint = computed(() => (this.failed() ? 'The units could not be loaded. Close this and open it again to choose another.' : undefined));

  /** The units on offer by their code, and the one the item has even when it is no longer offered. */
  protected readonly units = computed<readonly SelectOption<number>[]>(() => {
    const offered = (this.offered() ?? []).map((unit) => ({ value: unit.id, label: unit.code, description: unit.name }));
    const { unitId, unitCode } = this.item;
    return unitId === null || offered.some((option) => option.value === unitId) ? offered : [...offered, { value: unitId, label: unitCode ?? String(unitId) }];
  });

  protected readonly save = (): Promise<FormSaveResult<ComparisonQuantity>> => {
    const value = this.form.getRawValue();
    return Promise.resolve({ ok: true, value: { quantity: parseQuantity(value.quantity) as number, unitId: value.unitId } });
  };
}
