import { Component, computed, inject, input, signal } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { DataCell, DataColumn, DataTable, Disclosure, ModalService, RowActions, StatusBadge, TextInput, Tooltip, formatDate, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { pricedCount, rowAmount, typedTotals, type AnswerRow, type AnswerTexts } from './quotation-answers';
import { QuotationLineDialog, type QuotationLineDialogData } from './quotation-line-dialog';
import { formatAmount, money, quantityOf, totalWords, type QuotationLine } from './quotation-models';
import { NEW_ITEM } from './revision-rows';

/**
 * The items of one version of a quotation: what was asked, and what the supplier answers. While it can be answered, the price, the currency and the days are typed in the table itself and
 * the rest in a small window from the row (`QuotationLineDialog`); every cell is one of the form's own controls, so that what is wrong is said beside it. Only looked at, it is words.
 *
 * What is asked differently from the version before is said under the item, and the last price of the versions before beside the new one. The total is of the items that have a price, so
 * it is always said how many of them do.
 *
 * Enter goes to the same field of the next item, as it does in a sheet. Elsewhere in a window it saves, which is not what a person means who is typing prices one under the other.
 */
@Component({
  selector: 'erp-quotation-lines',
  imports: [ReactiveFormsModule, DataCell, DataColumn, DataTable, Disclosure, RowActions, StatusBadge, TextInput, Tooltip],
  host: { '(keydown.enter)': 'goOn($event)' },
  template: `
    <erp-data-table label="Items" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No items" [emptyDescription]="emptyText()">
      <erp-column id="number" header="#" width="fit" align="end">
        <ng-template erpCell let-row>{{ row.line.number }}</ng-template>
      </erp-column>
      <erp-column id="item" header="Item" primary>
        <ng-template erpCell let-row>
          <div class="item">
            <span>{{ row.line.description }}</span>
            @if (identity(row.line); as words) {
              <span class="note">{{ words }}</span>
            }
            @if (row.line.certificates.length > 0) {
              <ul class="codes" role="list" aria-label="Certificates asked for">
                @for (certificate of row.line.certificates; track certificate.id) {
                  <li [erpTooltip]="certificate.name" [erpTooltipDescribes]="false">
                    <erp-status-badge tone="neutral" [label]="certificate.code" /><span class="visually-hidden">{{ certificate.name }}</span>
                  </li>
                }
              </ul>
            }
            @if (isNew(row.line)) {
              <span><erp-status-badge tone="accent" [label]="newItem" /></span>
            } @else if (row.line.changes.length > 0) {
              <span class="changed">
                <erp-status-badge tone="accent" label="Changed" />
                <span class="note">{{ row.line.changes.join('; ') }}</span>
              </span>
            }
            @if (row.line.specification; as specification) {
              <erp-disclosure label="Specification"><p class="specification">{{ specification }}</p></erp-disclosure>
            }
          </div>
        </ng-template>
      </erp-column>
      <erp-column id="quantity" header="Quantity" align="end">
        <ng-template erpCell let-row>{{ quantity(row.line) }}</ng-template>
      </erp-column>
      <erp-column id="requiredDate" header="Needed by" hideBelow="lg" width="fit">
        <ng-template erpCell let-row>{{ row.line.requiredDate === null ? '' : date(row.line.requiredDate) }}</ng-template>
      </erp-column>
      <erp-column id="unitPrice" header="Unit price" align="end">
        <ng-template erpCell let-row>
          @if (editable()) {
            <erp-text-input
              class="price"
              size="sm"
              inputmode="decimal"
              autocomplete="off"
              [ariaLabel]="'Unit price of item ' + row.line.number"
              [hint]="previous(row.line)"
              [formControl]="row.answers.controls.unitPrice"
            />
          } @else {
            @if (row.line.unitPrice !== null) {
              <span class="figure">{{ priceOf(row.line) }}</span>
            } @else {
              <span aria-hidden="true">—</span><span class="visually-hidden">No price</span>
            }
            @if (previous(row.line); as was) {
              <span class="before">{{ was }}</span>
            }
          }
        </ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="currency" header="Currency">
          <ng-template erpCell let-row>
            <erp-text-input
              class="code"
              size="sm"
              maxlength="3"
              autocomplete="off"
              [ariaLabel]="'Currency of item ' + row.line.number"
              [formControl]="row.answers.controls.currency"
            />
          </ng-template>
        </erp-column>
      }
      <erp-column id="deliveryDays" header="Delivery (days)" align="end">
        <ng-template erpCell let-row>
          @if (editable()) {
            <erp-text-input
              class="days"
              size="sm"
              inputmode="numeric"
              maxlength="4"
              autocomplete="off"
              [ariaLabel]="'Delivery days of item ' + row.line.number"
              [formControl]="row.answers.controls.deliveryDays"
            />
          } @else {
            {{ row.line.deliveryDays }}
          }
        </ng-template>
      </erp-column>
      <erp-column id="amount" header="Amount" align="end">
        <ng-template erpCell let-row><span class="figure">{{ amount(row) }}</span></ng-template>
      </erp-column>
      <erp-column id="offer" header="Offered">
        <ng-template erpCell let-row>
          <div class="offer">
            @for (words of offered(row); track $index) {
              <span>{{ words }}</span>
            }
          </div>
        </ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row><erp-row-actions [actions]="actions" [context]="'item ' + row.line.number" (action)="edit(row)" /></ng-template>
        </erp-column>
      }
    </erp-data-table>

    @if (rows().length > 0) {
      <p class="total">
        <span class="note">{{ progress() }}</span>
        @for (sum of sums(); track sum) {
          <strong class="figure">{{ sum }}</strong>
        }
      </p>
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    .item,
    .offer {
      display: grid;
      gap: var(--erp-space-1);
    }

    /* Wide enough to read a description in: the table scrolls inside its own box. */
    .item {
      min-inline-size: calc(var(--erp-space-16) * 3);
    }

    .offer {
      min-inline-size: calc(var(--erp-space-16) * 2);
      white-space: pre-wrap;
    }

    .note,
    .before {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .before {
      display: block;
      white-space: nowrap;
    }

    .figure {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .changed {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
    }

    .codes {
      display: flex;
      flex-wrap: wrap;
      gap: var(--erp-space-1);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .specification {
      margin: 0;
      white-space: pre-wrap;
      font-weight: var(--erp-font-weight-regular);
    }

    .price {
      min-inline-size: calc(var(--erp-space-16) * 2);
    }

    .code,
    .days {
      min-inline-size: calc(var(--erp-space-16) + var(--erp-space-8));
    }

    .total {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      justify-content: flex-end;
      gap: var(--erp-space-4);
      margin: 0;
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class QuotationLines {
  private readonly modals = inject(ModalService);

  readonly rows = input.required<readonly AnswerRow[]>();
  readonly editable = input(false);
  /** The currency the supplier was asked to quote in. */
  readonly currency = input<string | null>(null);
  /** What is said while there are no items. */
  readonly emptyText = input('Choose the RFQ and the supplier to see what was asked.');

  protected readonly actions: readonly RowAction[] = [{ id: 'edit', label: 'All answers', icon: 'pencil' }];

  /** Tells one row from another: a number of its own for every set of fields, so that the rows of another version are other rows, even when their items have the same numbers. */
  private readonly keys = new WeakMap<AnswerRow, number>();
  private nextKey = 0;
  protected readonly rowKey = (row: AnswerRow): number => {
    let key = this.keys.get(row);
    if (key === undefined) {
      key = this.nextKey++;
      this.keys.set(row, key);
    }
    return key;
  };

  protected readonly newItem = NEW_ITEM;
  /** The version before did not ask for it: there is nothing it was changed from. */
  protected readonly isNew = (line: QuotationLine): boolean => line.changes.length === 1 && line.changes[0] === NEW_ITEM;
  protected readonly quantity = quantityOf;
  protected readonly date = (day: string): string => formatDate(day);

  /** The company's item, the make and the part number that were asked for, on one line. */
  protected identity(line: QuotationLine): string {
    return [line.itemCode, line.manufacturerName, line.partNumber].filter((part) => part !== null && part !== '').join(' · ');
  }

  protected priceOf(line: QuotationLine): string {
    return line.unitPrice === null ? '' : money(line.unitPrice, line.currency);
  }

  /** The last price of the versions before: under the new one, or on the line under its field that is kept for a message, so that the fields of a row stay side by side. */
  protected previous(line: QuotationLine): string | undefined {
    return line.previousUnitPrice === null ? undefined : `Before: ${money(line.previousUnitPrice, line.previousCurrency)}`;
  }

  protected amount(row: AnswerRow): string {
    const amount = rowAmount(row);
    return amount === null ? '' : formatAmount(amount);
  }

  /** What is offered beside the price, one thing to a line: the make and its part number, where it comes from, and the remarks. */
  protected offered(row: AnswerRow): readonly string[] {
    // Read so that the cell is drawn again when the window with all the answers has been closed: the fields themselves are not signals.
    this.edited();
    const { offeredManufacturer, offeredPartNumber, countryOfOrigin, remarks } = row.answers.controls;
    const make = [offeredManufacturer.value.trim(), offeredPartNumber.value.trim()].filter((part) => part !== '').join(' · ');
    const origin = countryOfOrigin.value.trim();
    return [make, origin === '' ? '' : `Made in ${origin}`, remarks.value.trim()].filter((words) => words !== '');
  }

  /** From one field to the one below it. In the last row there is nowhere to go, and nothing happens. */
  protected goOn(event: Event): void {
    const cell = event.target instanceof HTMLInputElement ? event.target.closest('td') : null;
    if (cell === null) {
      return;
    }

    event.preventDefault();
    const below = cell.parentElement?.nextElementSibling?.children[cell.cellIndex]?.querySelector('input');
    below?.focus();
    below?.select();
  }

  private readonly totals = typedTotals(this.rows);
  protected readonly sums = computed(() => totalWords(this.totals()));
  protected readonly progress = computed(() => {
    const all = this.rows().length;
    const priced = pricedCount(this.rows());
    return priced === 0 ? 'No prices yet' : priced === all ? `Total of ${all === 1 ? 'the item' : `all ${all} items`}` : `Total of ${priced} of ${all} items`;
  });

  /** Counts the times the window has put answers in, which is when what is offered may be different. */
  private readonly edited = signal(0);

  protected async edit(row: AnswerRow): Promise<void> {
    const dialog = this.modals.open<QuotationLineDialog, AnswerTexts, QuotationLineDialogData>(QuotationLineDialog, {
      title: `Item ${row.line.number}`,
      mode: 'edit',
      size: 'lg',
      data: { line: row.line, answers: row.answers.getRawValue(), currency: this.currency() },
    });
    const answers = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (answers !== undefined && answers !== null) {
      row.answers.setValue(answers);
      row.answers.markAsDirty();
      this.edited.update((times) => times + 1);
    }
  }
}
