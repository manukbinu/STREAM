import { Component, Injector, afterNextRender, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { approvalName, supplierLabel, type ApprovalDetail } from '@erp/core';
import { Alert, DataCell, DataColumn, DataTable, Lookup, ModalService, RowActions, type LookupOption, type LookupSearch, type RowAction } from '@erp/ui';
import { lastValueFrom, map } from 'rxjs';
import type { ItemSupplierDetail, SupplierIdChoice } from './item-models';
import { ItemSupplierDialog, type ItemSupplierDialogData } from './item-supplier-dialog';
import { ItemsApi } from './items-api';

interface Row extends ItemSupplierDetail {
  /** Where the row is in the list. */
  readonly index: number;
}

const ACTIONS: readonly RowAction[] = [
  { id: 'approvals', label: 'Approved for…', icon: 'factory' },
  { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' },
];

/**
 * The suppliers an item is named for, and what each is approved for on it: a table with a row for each supplier, by its ID and name. A supplier is found by searching its ID or its name and
 * added to the top of the table; "Approved for…" on a row opens a small window to say which manufacturers it makes the item through (or local manufacture), with a remark each; a row is
 * taken away with its action. An enquiry for the item goes to these suppliers. The item's own Save keeps all of it.
 */
@Component({
  selector: 'erp-item-supplier-rows',
  imports: [Alert, DataCell, DataColumn, DataTable, Lookup, RowActions],
  template: `
    @if (problem(); as words) {
      <erp-alert tone="danger" heading="The suppliers cannot be saved like this">{{ words }}</erp-alert>
    }

    @if (editable()) {
      <erp-lookup
        label="Name a supplier for this item"
        icon="truck"
        placeholder="Search by supplier ID or name"
        hint="An enquiry for this item goes to these suppliers. Pick a supplier to add it to the top of the list below."
        [search]="find"
        [(value)]="chosen"
      />
    }

    <erp-data-table
      label="Suppliers named for this item"
      [rows]="rows()"
      [rowKey]="rowKey"
      emptyTitle="No supplier named"
      emptyDescription="An item that names no supplier is asked of its own manufacturers that have an email address and of the suppliers that deal in them; if that leaves nobody, of those that deal in its sub group or main group."
    >
      <erp-column id="supplier" header="Supplier" primary>
        <ng-template erpCell let-row>{{ label(row) }}</ng-template>
      </erp-column>
      <erp-column id="approvals" header="Approved for">
        <ng-template erpCell let-row>
          @if (row.approvals.length === 0) {
            <span class="none">Not stated</span>
          } @else {
            <ul class="approvals" [attr.aria-label]="'Approved for, ' + label(row)">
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
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actions" [context]="label(row)" (action)="act($event, row.index)" />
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
export class ItemSupplierRows {
  private readonly api = inject(ItemsApi);
  private readonly modals = inject(ModalService);
  private readonly injector = inject(Injector);

  /** The suppliers named for the item, each with what it is approved for. */
  readonly suppliers = input.required<readonly ItemSupplierDetail[]>();
  readonly editable = input(false);
  /** What the server said about the suppliers that no row can take, said above the table. */
  readonly problem = input<string | null>(null);
  readonly suppliersChange = output<readonly ItemSupplierDetail[]>();

  protected readonly actions = ACTIONS;
  protected readonly rows = computed<readonly Row[]>(() => this.suppliers().map((supplier, index) => ({ ...supplier, index })));
  protected readonly rowKey = (row: Row): number => row.id;
  protected readonly label = supplierLabel;
  protected readonly name = (approval: ApprovalDetail): string => approvalName(approval);
  /** The supplier just picked in the search: it goes into the table, and the box is emptied for the next one. */
  protected readonly chosen = signal<SupplierIdChoice | null>(null);

  /** The suppliers whose ID or name goes with what was typed, leaving out the ones that are named already. */
  protected readonly find: LookupSearch<SupplierIdChoice> = (term) =>
    this.api.supplierIds(term).pipe(
      map((found) => {
        const named = new Set(this.suppliers().map((supplier) => supplier.id));
        return found.filter((supplier) => !named.has(supplier.id)).map((supplier): LookupOption<SupplierIdChoice> => ({ value: supplier, label: supplierLabel(supplier) }));
      }),
    );

  constructor() {
    effect(() => {
      const picked = this.chosen();
      if (picked === null) {
        return;
      }

      untracked(() => {
        if (!this.suppliers().some((supplier) => supplier.id === picked.id)) {
          // At the top, under the box it was picked in: an item can name a hundred, and the server lists the one named last first too (docs/adr/0073).
          this.suppliersChange.emit([{ id: picked.id, code: picked.code, name: picked.name, approvals: [] }, ...this.suppliers()]);
        }

        // The box is emptied once it has been shown holding the supplier: emptied at once, what the binding says would not have changed, and nothing would be pushed to the box.
        afterNextRender(() => this.chosen.set(null), { injector: this.injector });
      });
    });
  }

  protected act(action: string, index: number): void {
    if (action === 'approvals') {
      void this.sayWhatItIsApprovedFor(index);
    } else {
      this.suppliersChange.emit(this.suppliers().filter((_, position) => position !== index));
    }
  }

  private async sayWhatItIsApprovedFor(index: number): Promise<void> {
    const supplier = this.suppliers()[index];
    const dialog = this.modals.open<ItemSupplierDialog, readonly ApprovalDetail[], ItemSupplierDialogData>(ItemSupplierDialog, {
      title: `Approved for: ${supplierLabel(supplier)}`,
      description: 'Which manufacturers this supplier makes the item through, or local manufacture.',
      mode: 'edit',
      size: 'lg',
      data: { supplier },
    });

    const approvals = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (approvals !== undefined && approvals !== null) {
      this.suppliersChange.emit(this.suppliers().map((held, position) => (position === index ? { ...held, approvals } : held)));
    }
  }
}
