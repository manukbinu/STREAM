import { Component, LOCALE_ID, computed, inject, input, output } from '@angular/core';
import { AddButton, Button, DataCell, DataColumn, DataTable, ModalService, PERMISSION_CHECKER, RowActions, StatusBadge, Tooltip, formatDate, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { supplierLabel } from '../record-parts/supplier-name';
import { MAKE_ITEMS_PERMISSION, RfqLineDialog, type RfqLineDialogData } from './rfq-line-dialog';
import { BASIS_TITLES, MAX_LINES, formatQuantity, needsItem, withNewItems, type RfqLineRow, type SupplierResolution } from './rfq-models';

interface Row extends RfqLineRow {
  /** Where the row is in the list. A row has no number of its own: its line number is its place, so removing one renumbers the rest. */
  readonly index: number;
  /** "Line 3": what names the row to a screen reader. */
  readonly name: string;
  readonly quantityText: string;
  readonly neededBy: string;
  readonly actions: readonly RowAction[];
}

/** The suppliers of a line, as a title for them: where they were found. */
export const suppliersTitle = (found: SupplierResolution): string => (found.basis === null ? 'Suppliers' : BASIS_TITLES[found.basis]);

/**
 * The lines of an RFQ: a table with a row for each, added and changed in a small window and moved or removed from here. The lines belong to
 * the form, which keeps them and sends them with the RFQ; nothing here is saved by itself. A supplier is shown by its ID and name.
 */
@Component({
  selector: 'erp-rfq-lines',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, RowActions, StatusBadge, Tooltip],
  template: `
    @if (editable()) {
      <div class="actions">
        @if (canOpenItems()) {
          <erp-button icon="pencil" [loading]="addingItems()" (action)="itemsRequested.emit()">Add the missing items</erp-button>
        }
        @if (canMakeItems()) {
          <erp-button icon="package" [disabled]="addingItems()" (action)="makeNewItems()">Make new items for the lines without one</erp-button>
        }
        <erp-add-button label="Add line" [disabled]="!canAdd() || addingItems()" (action)="edit(null)" />
      </div>
    }

    <erp-data-table label="Lines" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No lines yet" emptyDescription="Add the items the customer asked for.">
      <erp-column id="number" header="#" width="fit" align="end">
        <ng-template erpCell let-row>{{ row.index + 1 }}</ng-template>
      </erp-column>
      <erp-column id="customerLineReference" header="Customer's line ref." hideBelow="lg">
        <ng-template erpCell let-row>{{ row.customerLineReference }}</ng-template>
      </erp-column>
      <erp-column id="customerMaterialNumber" header="Customer's material no." hideBelow="lg">
        <ng-template erpCell let-row>{{ row.customerMaterialNumber }}</ng-template>
      </erp-column>
      <erp-column id="description" header="Description" primary>
        <ng-template erpCell let-row>{{ row.description }}</ng-template>
      </erp-column>
      <erp-column id="item" header="Item">
        <ng-template erpCell let-row>
          @if (row.newItem; as made) {
            <span class="item"><erp-status-badge tone="accent" label="New item" />{{ made.code || 'ID given when saved' }}</span>
          } @else if (row.itemCode) {
            {{ row.itemCode }} — {{ row.itemName }}
          } @else {
            <span class="muted">No item yet</span>
          }
        </ng-template>
      </erp-column>
      <erp-column id="certificates" header="Certificates" hideBelow="md">
        <ng-template erpCell let-row>
          @if (row.certificates.length > 0) {
            <ul class="ids" role="list" aria-label="Certificates">
              @for (certificate of row.certificates; track certificate.id) {
                <li [erpTooltip]="certificate.name" [erpTooltipDescribes]="false">
                  <erp-status-badge tone="neutral" [label]="certificate.code" /><span class="visually-hidden">{{ certificate.name }}</span>
                </li>
              }
            </ul>
          } @else {
            <span aria-hidden="true">—</span><span class="visually-hidden">No certificates</span>
          }
        </ng-template>
      </erp-column>
      <erp-column id="quantity" header="Quantity" align="end">
        <ng-template erpCell let-row>{{ row.quantityText }}</ng-template>
      </erp-column>
      <erp-column id="requiredDate" header="Needed by" hideBelow="md">
        <ng-template erpCell let-row>{{ row.neededBy }}</ng-template>
      </erp-column>
      <erp-column id="suppliers" header="Suppliers">
        <ng-template erpCell let-row>
          @if (row.suppliers; as found) {
            @if (found.suppliers.length > 0) {
              <ul class="named" role="list" [attr.aria-label]="title(found)" [erpTooltip]="title(found)" [erpTooltipDescribes]="false">
                @for (supplier of found.suppliers; track supplier.id) {
                  <li>{{ label(supplier) }}</li>
                }
              </ul>
            } @else {
              <span class="muted">No supplier found</span>
            }
          } @else {
            <span aria-hidden="true">—</span><span class="visually-hidden">No suppliers known</span>
          }
        </ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="row.actions" [context]="row.name" (action)="act($event, row.index)" />
          </ng-template>
        </erp-column>
      }
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
    }

    .actions {
      display: flex;
      flex-wrap: wrap;
      gap: var(--erp-space-2);
      justify-content: flex-end;
    }

    .item {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
    }

    .named {
      display: grid;
      gap: var(--erp-space-1);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .muted {
      color: var(--erp-color-text-muted);
    }

    .visually-hidden {
      position: absolute;
      width: 1px;
      height: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class RfqLines {
  private readonly modals = inject(ModalService);
  private readonly locale = inject(LOCALE_ID);
  private readonly checker = inject(PERMISSION_CHECKER);

  /** The lines, in their order. */
  readonly lines = input.required<readonly RfqLineRow[]>();
  readonly editable = input(false);
  /**
   * The lines without an item may be completed in the Item window, one item after another. The window that holds the lines says so, because it knows whether the RFQ is
   * saved, whether the person may change it and make items, and whether the application can open that window; the button is there while some line has no item.
   */
  readonly canAddItems = input(false);
  /** Those windows are being gone through: what would change the lines waits until they are done. */
  readonly addingItems = input(false);
  readonly linesChange = output<readonly RfqLineRow[]>();
  /** The person asked for the Item window of each item the lines still lack. */
  readonly itemsRequested = output<void>();

  protected readonly canAdd = computed(() => this.lines().length < MAX_LINES);
  /** Some line has no item and has not asked for one, and the window it is in can have the items made: the one press that opens their windows. */
  protected readonly canOpenItems = computed(() => this.canAddItems() && this.lines().some(needsItem));
  /** Some line has no item and has not asked for one, and the person may make items: the one press that asks for all of them. */
  protected readonly canMakeItems = computed(() => this.checker.can(MAKE_ITEMS_PERMISSION) && this.lines().some(needsItem));
  protected readonly title = suppliersTitle;
  protected readonly label = supplierLabel;
  protected readonly rows = computed<readonly Row[]>(() => {
    const last = this.lines().length - 1;
    return this.lines().map((line, index) => ({
      ...line,
      index,
      name: `Line ${index + 1}`,
      quantityText: `${formatQuantity(line.quantity, this.locale)}${line.unitCode ? ` ${line.unitCode}` : ''}`,
      neededBy: line.requiredDate === null ? '' : formatDate(line.requiredDate),
      actions: [
        { id: 'edit', label: 'Edit', icon: 'pencil' },
        { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger' },
        { id: 'up', label: 'Move up', icon: 'arrow-up', hidden: index === 0 },
        { id: 'down', label: 'Move down', icon: 'arrow-down', hidden: index === last },
      ],
    }));
  });
  protected readonly rowKey = (row: Row): number => row.index;

  /** Asks for a new item for every line that has none: named as the line is, its ID left for the server to give, in order, when the RFQ is saved. */
  protected makeNewItems(): void {
    this.linesChange.emit(withNewItems(this.lines()));
  }

  protected act(action: string, index: number): void {
    switch (action) {
      case 'edit':
        void this.edit(index);
        break;
      case 'up':
        this.move(index, -1);
        break;
      case 'down':
        this.move(index, 1);
        break;
      default:
        this.linesChange.emit(this.lines().filter((_, position) => position !== index));
    }
  }

  private move(index: number, by: -1 | 1): void {
    const lines = [...this.lines()];
    const to = index + by;
    if (to < 0 || to >= lines.length) {
      return;
    }
    [lines[index], lines[to]] = [lines[to], lines[index]];
    this.linesChange.emit(lines);
  }

  protected async edit(index: number | null): Promise<void> {
    const line = index === null ? null : this.lines()[index];
    const dialog = this.modals.open<RfqLineDialog, RfqLineRow, RfqLineDialogData>(RfqLineDialog, {
      title: index === null ? 'Add line' : `Edit line ${index + 1}`,
      mode: line === null ? 'create' : 'edit',
      size: 'lg',
      // Two lines cannot make two items with one ID: the dialog is told which IDs the other lines have asked for.
      data: { line, otherNewItemCodes: this.lines().flatMap((other, position) => (position !== index && other.newItem !== null && other.newItem.code !== '' ? [other.newItem.code] : [])) },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      this.linesChange.emit(index === null ? [...this.lines(), saved] : this.lines().map((old, position) => (position === index ? saved : old)));
    }
  }
}
