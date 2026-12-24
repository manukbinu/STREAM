import { Component, computed, input, output } from '@angular/core';
import { DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton, type RowTone } from '@erp/ui';
import { percentWords, unitPriceWords } from '../cost-sheets/cost-sheet-models';
import { amountWords, deliveryWords, quantityWords } from '../price-comparisons/comparison-models';
import { isReworded, type ProposalFigures, type ProposalItem } from './proposal-models';

/** A row under the table: what it is, and what it comes to. */
interface Sum {
  readonly label: string;
  readonly amount: string;
}

/**
 * The items as the customer reads them: their own numbers, what is offered, when it is delivered and what is asked for it. An item without a price is told as "Not quoted". The prices are those of the approved
 * cost sheet and are never changed here; how an item reads can be, in a window of its own. The table works nothing out: the figures are the server's.
 */
@Component({
  selector: 'erp-proposal-items',
  imports: [DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton],
  templateUrl: './proposal-items.html',
  styleUrl: './proposal-items.scss',
})
export class ProposalItems {
  readonly figures = input.required<ProposalFigures>();
  /** How single items read can be changed. */
  readonly editable = input(false);

  /** The person wants to put an item in words of their own. */
  readonly itemOpened = output<ProposalItem>();

  protected readonly quantity = quantityWords;
  protected readonly delivery = deliveryWords;
  protected readonly reworded = isReworded;
  protected readonly rowKey = (item: ProposalItem): string => item.key;
  protected readonly tone = (item: ProposalItem): RowTone | null => (item.isOffered ? null : 'muted');

  /** What the items come to, and the VAT on it where the proposal has a VAT line. Nothing while the prices are not approved. */
  protected readonly sums = computed<readonly Sum[]>(() => {
    const { currency, total, vatPercent, vatAmount, totalWithVat } = this.figures();
    if (total === null) {
      return [];
    }
    const [money, sum] = [currency === null ? '' : ` ${currency}`, { label: '', amount: this.amount(total) }];
    return vatPercent === null || vatAmount === null
      ? [{ ...sum, label: `Total${money}` }]
      : [
          { ...sum, label: `Total without VAT${money}` },
          { label: `VAT ${percentWords(vatPercent)}`, amount: this.amount(vatAmount) },
          { label: `Total${money}`, amount: this.amount(totalWithVat) },
        ];
  });

  /** The numbers the customer knows the item by. */
  protected numbers(item: ProposalItem): string {
    return [item.customerLineReference && `Customer line ${item.customerLineReference}`, item.materialNumber && `Material ${item.materialNumber}`].filter(Boolean).join(' · ');
  }

  protected amount(value: number | null): string {
    return value === null ? '' : amountWords(value, this.figures().decimals);
  }

  protected unitPrice(item: ProposalItem): string {
    return item.unitPrice === null ? '' : unitPriceWords(item.unitPrice, this.figures());
  }
}
