import { Component, input } from '@angular/core';
import { DataCell, DataColumn, DataTable } from '@erp/ui';
import { amountWords } from '../price-comparisons/comparison-models';
import { chargeValueWords, type CostCharge } from './cost-sheet-models';

/** Charges that are only looked at: what each is for, what was entered for it, and what it comes to. */
@Component({
  selector: 'erp-charge-list',
  imports: [DataCell, DataColumn, DataTable],
  template: `
    @if (charges().length > 0) {
      <erp-data-table [label]="label()" [rows]="charges()" [rowKey]="rowKey">
        <erp-column id="type" header="Type" primary>
          <ng-template erpCell let-row>{{ row.chargeTypeName }}</ng-template>
        </erp-column>
        <erp-column id="description" header="Description">
          <ng-template erpCell let-row
            ><span class="words">{{ row.description }}</span></ng-template
          >
        </erp-column>
        <erp-column id="value" header="Charge" align="end" width="fit">
          <ng-template erpCell let-row
            ><span class="figure">{{ value(row) }}</span></ng-template
          >
        </erp-column>
        <erp-column id="amount" [header]="currency() === null ? 'Comes to' : 'In ' + currency()" align="end" width="fit">
          <ng-template erpCell let-row
            ><span class="figure">{{ amount(row) }}</span></ng-template
          >
        </erp-column>
      </erp-data-table>
    } @else {
      <p class="none">{{ none() }}</p>
    }
  `,
  styles: `
    .words {
      overflow-wrap: anywhere;
    }

    .figure {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .none {
      margin: 0;
      padding: var(--erp-space-3) var(--erp-data-table-cell-padding-x);
      color: var(--erp-color-text-muted);
    }
  `,
})
export class ChargeList {
  /** What the charges are for: the name of the table. */
  readonly label = input.required<string>();
  readonly charges = input.required<readonly CostCharge[]>();
  /** The currency of the cost sheet, and how many decimals an amount of it is written with. */
  readonly currency = input.required<string | null>();
  readonly decimals = input.required<number>();
  /** What stands there when there are none. */
  readonly none = input('No charges.');

  protected readonly value = chargeValueWords;
  protected readonly amount = (charge: CostCharge): string => (charge.amount === null ? '' : amountWords(charge.amount, this.decimals()));
  // Two charges may be the same in every word: it is the place that tells them apart.
  protected readonly rowKey = (charge: CostCharge): number => this.charges().indexOf(charge);
}
