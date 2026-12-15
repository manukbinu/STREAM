import { Component, Injector, afterNextRender, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { approvalName, type ApprovalDetail } from '@erp/core';
import { DataCell, DataColumn, DataTable, Lookup, RowActions, StatusBadge, type LookupOption, type LookupSearch, type RowAction } from '@erp/ui';
import { map } from 'rxjs';
import type { ItemChoice, SupplierItem } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

/** The right to change items. Naming a supplier for an item is the item's own list of suppliers, written from this side, so it takes that right. */
export const NAME_ITEMS_PERMISSION = 'procurement.basic.items.item.edit';

const ACTIONS: readonly RowAction[] = [{ id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' }];

/**
 * The items a supplier is named for: the same list as the suppliers named in each item's own window, read and written from the supplier's side. Items are many, so one is found by
 * searching for its ID, name or part number and added to the table; a row is taken away with its action. An item that has been switched off is still named, and says so.
 * What the supplier is approved for on each item (the manufacturers, or local manufacture, with a remark each) is shown beside it and is not changed here: it is the item's own, and
 * is changed in the item's window.
 */
@Component({
  selector: 'erp-supplier-items',
  imports: [DataCell, DataColumn, DataTable, Lookup, RowActions, StatusBadge],
  template: `
    @if (editable()) {
      <erp-lookup
        label="Name this supplier for an item"
        icon="package"
        placeholder="Search by ID, name or part number"
        hint="Pick an item to add it below."
        [search]="find"
        [(value)]="chosen"
      />
    }

    <erp-data-table
      label="Items this supplier is named for"
      [rows]="rows()"
      [rowKey]="rowKey"
      emptyTitle="No items named"
      emptyDescription="Items this supplier is not named for are asked of it through their manufacturer, sub group or main group."
    >
      <erp-column id="code" header="Item ID" primary>
        <ng-template erpCell let-row>{{ row.code }}</ng-template>
      </erp-column>
      <erp-column id="name" header="Name">
        <ng-template erpCell let-row>{{ row.name }}</ng-template>
      </erp-column>
      <erp-column id="approvals" header="Approved for">
        <ng-template erpCell let-row>
          @if (row.approvals.length === 0) {
            <span class="none">Not stated</span>
          } @else {
            <ul class="approvals" [attr.aria-label]="'Approved for, ' + row.code">
              @for (approval of row.approvals; track $index) {
                <li>
                  <span class="who">{{ name(approval) }}</span>
                  @if (approval.remarks) {
                    &ngsp;<span class="remarks">{{ approval.remarks }}</span>
                  }
                </li>
              }
            </ul>
          }
        </ng-template>
      </erp-column>
      <erp-column id="status" header="Status" width="fit">
        <ng-template erpCell let-row>
          @if (!row.isActive) {
            <erp-status-badge tone="neutral" label="Switched off" />
          }
        </ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actions" [context]="row.code" (action)="remove(row.id)" />
          </ng-template>
        </erp-column>
      }
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-width: 0;
    }

    .approvals {
      display: grid;
      gap: var(--erp-space-1);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .remarks {
      margin-inline-start: var(--erp-space-2);
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .none {
      color: var(--erp-color-text-muted);
    }
  `,
})
export class SupplierItems {
  private readonly api = inject(SuppliersApi);
  private readonly injector = inject(Injector);

  /** The items the supplier is named for. */
  readonly items = input.required<readonly SupplierItem[]>();
  readonly editable = input(false);
  readonly itemsChange = output<readonly SupplierItem[]>();

  protected readonly actions = ACTIONS;
  protected readonly rows = computed(() => this.items());
  protected readonly name = (approval: ApprovalDetail): string => approvalName(approval);
  protected readonly rowKey = (row: SupplierItem): number => row.id;
  /** The item just picked in the search: it goes into the table, and the box is emptied for the next one. */
  protected readonly chosen = signal<ItemChoice | null>(null);

  /** The items that go with what was typed, leaving out the ones the supplier is already named for. */
  protected readonly find: LookupSearch<ItemChoice> = (term) =>
    this.api.findItems(term).pipe(
      map((found) => {
        const named = new Set(this.items().map((item) => item.id));
        return found.filter((item) => !named.has(item.id)).map((item): LookupOption<ItemChoice> => ({ value: item, label: `${item.code} — ${item.name}` }));
      }),
    );

  constructor() {
    effect(() => {
      const picked = this.chosen();
      if (picked === null) {
        return;
      }

      untracked(() => {
        if (!this.items().some((item) => item.id === picked.id)) {
          // Nothing is approved for the supplier on an item it has just been named for: that is said in the item's window.
          this.itemsChange.emit([...this.items(), { id: picked.id, code: picked.code, name: picked.name, isActive: true, approvals: [] }]);
        }

        // The box is emptied once it has been shown holding the item: emptied at once, what the binding says would not have changed, and nothing would be pushed to the box.
        afterNextRender(() => this.chosen.set(null), { injector: this.injector });
      });
    });
  }

  protected remove(id: number): void {
    this.itemsChange.emit(this.items().filter((item) => item.id !== id));
  }
}
