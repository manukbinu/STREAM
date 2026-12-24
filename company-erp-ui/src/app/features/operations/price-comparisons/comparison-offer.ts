import { Component, computed, input, output } from '@angular/core';
import { Disclosure, Icon, Radio, StatusBadge } from '@erp/ui';
import { supplierLabel } from '../record-parts/supplier-name';
import { deliveryWords, offerOf, ownPriceWords, priceWords, type ComparisonFigures, type ComparisonItem, type ComparisonSupplier } from './comparison-models';

/** Remarks up to this long are read in the cell; longer ones are opened, so that one supplier's small print does not make every row a page. */
const SHORT = 90;

/**
 * What one supplier says about one item: a cell of the comparison. The price is in the currency of the comparison, and is a radio button while it can be selected, with the word "Lowest" at the
 * lowest one; under it what the supplier wrote when that is in another currency, the days, the make and where it is from, and whatever is pointed out. A price that cannot be compared has no
 * button, and says why. Whoever was not asked for the item, or gave no price, is said to be so in words.
 */
@Component({
  selector: 'erp-comparison-offer',
  imports: [Disclosure, Icon, Radio, StatusBadge],
  template: `
    @if (offer(); as said) {
      @if (said.unitPrice === null) {
        <span class="price quiet">Not quoted</span>
      } @else {
        <span class="price">
          @if (price(); as words) {
            @if (editable()) {
              <erp-radio [name]="group()" [checked]="selected()" [context]="context()" (chosen)="chosen.emit()"
                ><span class="figure">{{ words }}</span></erp-radio
              >
            } @else {
              <span class="figure" [class.chosen]="selected()">{{ words }}</span>
              @if (selected()) {
                <erp-icon class="tick" name="circle-check" label="Selected" />
              }
            }
            @if (said.isLowest) {
              <erp-status-badge tone="success" label="Lowest" />
            }
          } @else {
            <span class="figure">{{ own() }}</span>
            <erp-status-badge tone="neutral" label="Not compared" />
          }
        </span>
      }
      @if (facts(); as words) {
        <span class="quiet">{{ words }}</span>
      }
      @for (note of notes(); track note.code) {
        <span class="note"><erp-icon name="triangle-alert" size="sm" />{{ note.message }}</span>
      }
      @if (said.remarks; as remarks) {
        @if (remarks.length > short) {
          <erp-disclosure label="Remarks" plain><span class="quiet remarks">{{ remarks }}</span></erp-disclosure>
        } @else {
          <span class="quiet remarks">{{ remarks }}</span>
        }
      }
    } @else {
      <span class="price quiet">Not asked</span>
    }
  `,
  styles: `
    /* Room for a price with its mark, and for a note to be read in a few lines: the table scrolls inside its own box. On a phone it is what the first column leaves (see the table). */
    :host {
      display: grid;
      gap: var(--erp-space-1);
      min-inline-size: min(calc(var(--erp-space-16) * 2.75), calc(58cqi - 4 * var(--erp-data-table-cell-padding-x)));
    }

    /* As tall as something to press, whether it is or not: what the suppliers say of one item stands level. */
    .price {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-1) var(--erp-space-2);
      min-block-size: var(--erp-control-height-sm);
    }

    .figure {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .chosen {
      font-weight: var(--erp-font-weight-semibold);
    }

    .tick {
      color: var(--erp-color-primary-text);
    }

    .quiet,
    .note {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .note {
      display: flex;
      align-items: flex-start;
      gap: var(--erp-space-1);
    }

    .note erp-icon {
      flex: none;
      margin-block-start: var(--erp-space-1);
      color: var(--erp-color-warning-text);
    }

    .remarks {
      overflow-wrap: anywhere;
      white-space: pre-line;
    }
  `,
})
export class ComparisonOfferCell {
  readonly item = input.required<ComparisonItem>();
  readonly supplier = input.required<ComparisonSupplier>();
  readonly figures = input.required<Pick<ComparisonFigures, 'currency' | 'decimals'>>();
  /** It is the one that is on for the item. */
  readonly selected = input(false);
  readonly editable = input(false);

  /** The person selects this supplier for the item. */
  readonly chosen = output<void>();

  protected readonly short = SHORT;
  protected readonly offer = computed(() => offerOf(this.item(), this.supplier().supplierId));
  /** The answers to one item are one group of radio buttons, whichever column they are in. */
  protected readonly group = computed(() => answerGroupName(this.item()));
  protected readonly context = computed(() => `from ${supplierLabel(this.supplier())} for item ${this.item().number}, ${this.item().description}`);

  /** The price that is compared; null for one that cannot be. */
  protected readonly price = computed(() => {
    const offer = this.offer();
    return offer === null || offer.price === null || !offer.canBeSelected ? null : priceWords(offer.price, offer, this.figures());
  });
  protected readonly own = computed(() => {
    const offer = this.offer();
    return offer === null ? null : ownPriceWords(offer, this.figures());
  });
  /** On one line: what the supplier wrote when that is not the price above, how long it takes, and what is offered. */
  protected readonly facts = computed(() => {
    const offer = this.offer();
    if (offer === null) {
      return null;
    }
    const make = [offer.offeredManufacturer, offer.offeredPartNumber].filter(Boolean).join(' ');
    return [this.price() === null ? null : this.own(), offer.deliveryDays === null ? null : deliveryWords(offer.deliveryDays), make, offer.countryOfOrigin].filter(Boolean).join(' · ');
  });
  /** That the currency of the comparison is still to be chosen is true of every price: it is said once, above the table. */
  protected readonly notes = computed(() => (this.offer()?.notes ?? []).filter((note) => note.code !== 'currency_to_choose'));
}

export const answerGroupName = (item: Pick<ComparisonItem, 'key'>): string => `comparison-${item.key}`;
