import { Component, computed, input, output } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton, Radio, StatusBadge, Textarea, type RowTone } from '@erp/ui';
import { itemIdentity } from '../record-parts/item-identity';
import type { ComparisonAnswer, ComparisonDecisions } from './comparison-decisions';
import { MAX_REASON, amountWords, countWords, offerOf, quantityWords, type ComparisonFigures, type ComparisonItem, type ComparisonSupplier } from './comparison-models';
import { ComparisonOfferCell, answerGroupName } from './comparison-offer';

/** One of the rows that sum the table up. */
interface Sum {
  readonly label: string;
  readonly of: (supplier: ComparisonSupplier) => string;
  readonly selected: string;
}

/** What the last column says of an item. */
type Selection =
  | { readonly kind: 'offered'; readonly amount: string; readonly supplier: string }
  | { readonly kind: 'none'; readonly words: string }
  | { readonly kind: 'undecided' };

/**
 * The prices side by side: a row for each item, a column for each supplier that has given prices, in the order of their IDs, and at the end what is selected. While the comparison can be changed,
 * the answers to an item are radio buttons of one group: a supplier, or that nobody quotes it, or that it is left out. Whoever does not take the lowest price says why beside it.
 *
 * It keeps nothing and works nothing out. What is on is the person's decision (`decisions`), so a button answers at once; the figures are the server's, and follow a moment later.
 */
@Component({
  selector: 'erp-comparison-table',
  imports: [ReactiveFormsModule, ComparisonOfferCell, DataCell, DataColumn, DataFooterCell, DataTable, Disclosure, IconButton, Radio, StatusBadge, Textarea],
  templateUrl: './comparison-table.html',
  styleUrl: './comparison-table.scss',
})
export class ComparisonTable {
  readonly figures = input.required<ComparisonFigures>();
  readonly decisions = input.required<ComparisonDecisions>();
  readonly editable = input(false);

  /** The person wants another quantity or unit for an item. */
  readonly changeQuantity = output<ComparisonItem>();

  protected readonly maxReason = MAX_REASON;
  protected readonly quantity = quantityWords;
  protected readonly identity = itemIdentity;
  protected readonly group = answerGroupName;
  protected readonly rowKey = (item: ComparisonItem): string => item.key;
  /** An item that is left out is still there, to be taken in again. */
  protected readonly tone = (item: ComparisonItem): RowTone | null => (this.answerOf(item) === 'left_out' ? 'muted' : null);

  protected readonly sums = computed<readonly Sum[]>(() => {
    const figures = this.figures();
    const amount = (value: number | null): string => (figures.currency === null || value === null ? '' : amountWords(value, figures.decimals));
    return [
      { label: 'Items priced', of: (supplier) => countWords(supplier.itemsPriced, figures.itemCount), selected: countWords(figures.offeredCount, figures.itemCount) },
      { label: figures.currency === null ? 'Total' : `Total ${figures.currency}`, of: (supplier) => amount(supplier.total), selected: amount(figures.selectedTotal) },
    ];
  });

  /** What is on for an item: what the person decided, while they can; else what was kept. */
  protected answerOf(item: ComparisonItem): ComparisonAnswer | null {
    return this.editable() ? this.decisions().answerOf(item) : item.outcome === 'offered' ? item.selectedSupplierId : item.outcome;
  }

  protected selectionOf(item: ComparisonItem): Selection {
    const answer = this.answerOf(item);
    if (answer === 'not_quoted' || answer === 'left_out') {
      return { kind: 'none', words: answer === 'left_out' ? 'Left out' : 'Not quoted' };
    }
    const offer = offerOf(item, answer);
    const supplier = this.figures().suppliers.find((one) => one.supplierId === answer);
    return offer === null || offer.amount === null || !offer.canBeSelected || supplier === undefined
      ? { kind: 'undecided' }
      : { kind: 'offered', amount: amountWords(offer.amount, this.figures().decimals), supplier: supplier.code };
  }

  protected about(item: ComparisonItem): string {
    return `for item ${item.number}, ${item.description}`;
  }
}
