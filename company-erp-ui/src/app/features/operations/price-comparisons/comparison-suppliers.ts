import { Component, computed, input } from '@angular/core';
import { DataCell, DataColumn, DataTable, RecordLink, formatDate } from '@erp/ui';
import { supplierLabel } from '../record-parts/supplier-name';
import { versionName } from '../supplier-quotations/quotation-models';
import type { ComparisonFigures, ComparisonNote } from './comparison-models';

interface Row {
  readonly supplierId: number;
  readonly supplier: string;
  readonly quotationId: number | null;
  readonly quotationNumber: string | null;
  /** The version whose prices are compared; null while there are none. */
  readonly version: string | null;
  readonly validUntil: string | null;
  readonly deliveryTerms: string | null;
  readonly remarks: string | null;
  readonly notes: readonly ComparisonNote[];
}

/**
 * Where the prices are from: the quotation of each supplier and the version of it that counts, until when it is valid, on what delivery terms it was asked for and what the supplier says itself (that it
 * quotes on others, or what comes on top), with what is pointed out about it; and after them the suppliers that were asked and have given no price yet.
 */
@Component({
  selector: 'erp-comparison-suppliers',
  imports: [DataCell, DataColumn, DataTable, RecordLink],
  template: `
    <erp-data-table label="The suppliers' quotations" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No quotations" emptyDescription="No supplier has a quotation for this RFQ.">
      <erp-column id="supplier" header="Supplier" primary>
        <ng-template erpCell let-row>{{ row.supplier }}</ng-template>
      </erp-column>
      <erp-column id="quotation" header="Quotation">
        <ng-template erpCell let-row>
          @if (row.quotationId !== null) {
            @if (linked()) {
              <erp-record-link list="/operations/supplier-quotations" [view]="row.quotationId">{{ row.quotationNumber }}</erp-record-link>
            } @else {
              {{ row.quotationNumber }}
            }
          }
          <span class="quiet">{{ row.version ?? 'No price yet' }}</span>
        </ng-template>
      </erp-column>
      <erp-column id="validUntil" header="Valid until" width="fit">
        <ng-template erpCell let-row>{{ row.validUntil }}</ng-template>
      </erp-column>
      <erp-column id="deliveryTerms" header="Delivery terms asked for">
        <ng-template erpCell let-row>{{ row.deliveryTerms }}</ng-template>
      </erp-column>
      <erp-column id="remarks" header="Supplier's remarks">
        <ng-template erpCell let-row
          ><span class="words">{{ row.remarks }}</span></ng-template
        >
      </erp-column>
      <erp-column id="notes" header="Pointed out">
        <ng-template erpCell let-row>
          @for (note of row.notes; track note.code) {
            <span class="note">{{ note.message }}</span>
          }
        </ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    .quiet,
    .note {
      display: block;
    }

    .words {
      white-space: pre-line;
    }

    .quiet {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class ComparisonSuppliers {
  readonly figures = input.required<Pick<ComparisonFigures, 'suppliers' | 'withoutPrices'>>();
  /** A quotation can be opened from here: the person may see quotations, and nothing would be lost by going there. */
  readonly linked = input(false);

  protected readonly rowKey = (row: Row): number => row.supplierId;
  protected readonly rows = computed<readonly Row[]>(() => [
    ...this.figures().suppliers.map((supplier) => ({
      supplierId: supplier.supplierId,
      supplier: supplierLabel(supplier),
      quotationId: supplier.quotationId,
      quotationNumber: supplier.quotationNumber,
      version: versionName(supplier.version),
      validUntil: supplier.validUntil === null ? null : formatDate(supplier.validUntil),
      deliveryTerms: supplier.deliveryTerms,
      remarks: supplier.remarks,
      notes: supplier.notes,
    })),
    ...this.figures().withoutPrices.map((supplier) => ({
      supplierId: supplier.supplierId,
      supplier: supplierLabel(supplier),
      quotationId: supplier.quotationId,
      quotationNumber: supplier.quotationNumber,
      version: null,
      validUntil: null,
      deliveryTerms: null,
      remarks: null,
      notes: [],
    })),
  ]);
}
