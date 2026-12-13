import { Component, computed, inject, input, output } from '@angular/core';
import { AddButton, DataCell, DataColumn, DataTable, ModalService, RowActions, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { CustomerNumberDialog, type CustomerNumberDialogData } from './customer-number-dialog';
import type { CustomerChoice, CustomerPartNumber } from './item-models';

interface Row extends CustomerPartNumber {
  /** Where the row is in the list, which is how a row that has no id yet is told apart. */
  readonly index: number;
  /** What names the row to a screen reader: the customer's ID and the number. */
  readonly name: string;
}

const ACTIONS: readonly RowAction[] = [
  { id: 'edit', label: 'Edit', icon: 'pencil' },
  { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' },
];

/** The numbers customers call an item by: a table with a row for each, added and changed in a small dialog. */
@Component({
  selector: 'erp-customer-numbers',
  imports: [AddButton, DataCell, DataColumn, DataTable, RowActions],
  template: `
    @if (editable()) {
      <div class="actions">
        <erp-add-button label="Add customer part number" (action)="edit(null)" />
      </div>
    }

    <erp-data-table
      label="Customer part numbers"
      [rows]="rows()"
      [rowKey]="rowKey"
      emptyTitle="No customer part numbers yet"
      emptyDescription="The numbers your customers call this item by."
    >
      <erp-column id="customer" header="Customer" primary>
        <ng-template erpCell let-row>{{ row.customerCode }} — {{ row.customerName }}</ng-template>
      </erp-column>
      <erp-column id="materialNumber" header="Customer's part number">
        <ng-template erpCell let-row>{{ row.materialNumber }}</ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actions" [context]="row.name" (action)="act($event, row.index)" />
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
      justify-content: flex-end;
    }
  `,
})
export class CustomerNumbers {
  private readonly modals = inject(ModalService);

  readonly codes = input.required<readonly CustomerPartNumber[]>();
  /** The customers a number can be given for. */
  readonly customers = input.required<readonly CustomerChoice[]>();
  readonly editable = input(false);
  readonly codesChange = output<readonly CustomerPartNumber[]>();

  protected readonly actions = ACTIONS;
  protected readonly rows = computed<readonly Row[]>(() =>
    this.codes().map((code, index) => ({ ...code, index, name: `${code.customerCode} ${code.materialNumber}` })),
  );
  protected readonly rowKey = (row: Row): number => row.index;

  protected act(action: string, index: number): void {
    if (action === 'edit') {
      void this.edit(index);
    } else {
      this.codesChange.emit(this.codes().filter((_, position) => position !== index));
    }
  }

  protected async edit(index: number | null): Promise<void> {
    const row = index === null ? null : this.codes()[index];
    const dialog = this.modals.open<CustomerNumberDialog, CustomerPartNumber, CustomerNumberDialogData>(CustomerNumberDialog, {
      title: row === null ? 'Add customer part number' : 'Edit customer part number',
      mode: row === null ? 'create' : 'edit',
      size: 'md',
      data: { row, customers: this.customers(), others: this.codes().filter((_, position) => position !== index) },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      this.codesChange.emit(index === null ? [...this.codes(), saved] : this.codes().map((old, position) => (position === index ? saved : old)));
    }
  }
}
