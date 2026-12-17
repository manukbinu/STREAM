import { Component, input } from '@angular/core';
import { recordStatus } from '@erp/core/records';
import { DataCell, DataColumn, DataTable, StatusBadge } from '@erp/ui';
import type { SupplierMadeItem } from './supplier-models';

/**
 * The items a manufacturer makes, as its Supplies tab shows them: the items that list it among their own manufacturers, each with its ID and name, the part number that item's line for
 * the manufacturer gives, and whether the item is in use. It is only read: the lines are added and changed in the Item window, on its Manufacturer part numbers tab, and this table says so
 * when it has nothing to show.
 */
@Component({
  selector: 'erp-supplier-made-items',
  imports: [DataCell, DataColumn, DataTable, StatusBadge],
  template: `
    <erp-data-table
      label="Items this manufacturer makes"
      [rows]="items()"
      [rowKey]="rowKey"
      emptyTitle="No items yet"
      emptyDescription="No item lists this manufacturer yet. Add it on the item's Manufacturer part numbers tab."
    >
      <erp-column id="code" header="Item ID" primary>
        <ng-template erpCell let-row>{{ row.code }}</ng-template>
      </erp-column>
      <erp-column id="name" header="Name">
        <ng-template erpCell let-row>{{ row.name }}</ng-template>
      </erp-column>
      <erp-column id="partNumber" header="Part number">
        <ng-template erpCell let-row>{{ row.partNumber }}</ng-template>
      </erp-column>
      <erp-column id="status" header="Status" width="fit">
        <ng-template erpCell let-row><erp-status-badge [tone]="status(row).tone" [label]="status(row).label" /></ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }
  `,
})
export class SupplierMadeItems {
  /** The items the manufacturer makes, in the order the server sent them (by item ID). */
  readonly items = input.required<readonly SupplierMadeItem[]>();

  protected readonly rowKey = (row: SupplierMadeItem): number => row.id;
  /** An item that is switched off says so in words, as every status does; the list holds no deleted item. */
  protected readonly status = (row: SupplierMadeItem) => recordStatus({ isActive: row.isActive, isDeleted: false });
}
