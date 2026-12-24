import { Component, computed, input, output } from '@angular/core';
import { DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton, StatusBadge, type RowTone } from '@erp/ui';
import { amountWords, deliveryWords, quantityWords } from '../price-comparisons/comparison-models';
import { itemIdentity } from '../record-parts/item-identity';
import { supplierLabel } from '../record-parts/supplier-name';
import { percentWords, unitCostWords, unitPriceWords, type CostFigures, type CostItem } from './cost-sheet-models';

/** The row that sums the table up. */
interface Sum {
  readonly label: string;
  readonly cost: string;
  readonly charges: string;
  readonly profit: string;
  readonly total: string;
}

/**
 * What becomes of each item: whose price it is, what that comes to, the charges and the profit on top, and what the customer is asked for it. An item that nobody quotes is there without figures,
 * because the customer is told so. The table keeps nothing and works nothing out: the figures are the server's, and every row and the row of totals add up.
 */
@Component({
  selector: 'erp-cost-table',
  imports: [DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton, StatusBadge],
  templateUrl: './cost-table.html',
  styleUrl: './cost-table.scss',
})
export class CostTable {
  readonly figures = input.required<CostFigures>();
  /** Charges and a profit can be set for a single item. */
  readonly editable = input(false);

  /** The person wants to see, or to set, the charges and the profit of one item. */
  readonly itemOpened = output<CostItem>();

  protected readonly identity = itemIdentity;
  protected readonly quantity = quantityWords;
  protected readonly percent = percentWords;
  protected readonly delivery = deliveryWords;
  protected readonly rowKey = (item: CostItem): string => item.key;
  protected readonly tone = (item: CostItem): RowTone | null => (item.outcome === 'not_quoted' ? 'muted' : null);

  /** In a revision: what the customer was asked before stands beside what they are asked now. */
  protected readonly hasPrevious = computed(() => this.figures().items.some((item) => typeof item.previousUnitPrice === 'number'));

  protected readonly sums = computed<readonly Sum[]>(() => {
    const { currency, cost, chargesTotal, profit, total } = this.figures();
    return [{ label: currency === null ? 'Total' : `Total ${currency}`, cost: this.amount(cost), charges: this.amount(chargesTotal), profit: this.amount(profit), total: this.amount(total) }];
  });

  protected supplier(item: CostItem): string {
    return supplierLabel({ code: item.supplierCode ?? '', name: item.supplierName });
  }

  protected amount(value: number | null): string {
    return value === null ? '' : amountWords(value, this.figures().decimals);
  }

  protected unitCost(item: CostItem): string {
    return item.unitCost === null ? '' : unitCostWords(item.unitCost, this.figures());
  }

  protected unitPrice(price: number | null | undefined): string {
    return typeof price === 'number' ? unitPriceWords(price, this.figures()) : '';
  }

  /** Something was set for this item alone: there is something to look at. */
  protected hasOwn(item: CostItem): boolean {
    return item.ownCharges.length > 0 || item.ownProfitPercent !== null;
  }
}
