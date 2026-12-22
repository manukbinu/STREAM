import { Component, computed, inject } from '@angular/core';
import { WorkingContextStore } from '@erp/core';
import { injectEmptyText, injectRecordList, type RowCommand } from '@erp/core/records';
import {
  AddButton,
  Button,
  DataCell,
  DataColumn,
  DataTable,
  EmptyState,
  ExportMenu,
  FilterBar,
  ListPage,
  Lookup,
  NEWEST_FIRST,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  formatDate,
  injectListQuery,
  injectRecordRouting,
  localDay,
  localTime,
  toInstant,
  type LookupSearch,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { QuotationChoices } from './quotation-choices';
import { quotationModal } from './quotation-modal';
import { QUOTATION_STATUSES, quotationStatus, supplierOf, totalWords, versionName, type QuotationSummary } from './quotation-models';
import { QuotationsApi } from './quotations-api';

/** The values of the status filter, as the server spells them: everything not deleted, each status on its own, and the deleted ones. */
const STATUS_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All (not deleted)' },
  ...Object.entries(QUOTATION_STATUSES).map(([value, { label }]) => ({ value, label })),
  { value: 'deleted', label: 'Deleted' },
];
const STATUS_VALUES = STATUS_OPTIONS.map((option) => option.value);

/** An id from the address, as the lookup holds it. */
const idOf = (text: string): number | null => (text === '' ? null : Number(text));

/**
 * What suppliers quoted for the RFQs of the branch the person works in, or of every branch they may use while none is chosen (docs/adr/0067). Most are made by themselves when a supplier answers
 * by mail; one can be added by hand, in the branch of its RFQ, so adding needs no branch to be chosen.
 */
@Component({
  selector: 'erp-quotation-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Lookup, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './quotation-list.html',
  styles: `
    .note {
      display: block;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    /* A supplier has the longest name in the row: it is read in two or three lines, and not one word under the other. */
    .supplier {
      display: block;
      min-inline-size: calc(var(--erp-space-16) * 2.5);
    }

    .figure {
      display: block;
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .chooser {
      inline-size: calc(var(--erp-space-16) * 3.5);
    }
  `,
})
export class QuotationList {
  private readonly api = inject(QuotationsApi);
  private readonly choices = inject(QuotationChoices);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.supplierQuotation;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();
  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['number', 'rfq', 'status', 'receivedAt', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_VALUES }, rfqId: { default: '', numeric: true }, supplierId: { default: '', numeric: true } },
  });
  protected readonly list = injectRecordList<QuotationSummary>({
    api: this.api,
    query: this.query,
    noun: 'supplier quotation',
    nameOf: (quotation) => quotation.number,
    // Another company, or another branch, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(quotationModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly status = quotationStatus;
  protected readonly versionName = versionName;
  protected readonly totals = totalWords;
  protected readonly supplier = (quotation: QuotationSummary): string => supplierOf(quotation) ?? 'To be chosen';
  /** Said only when the total is not the whole: some items have no price yet. */
  protected readonly priced = (quotation: QuotationSummary): string | null =>
    quotation.pricedCount === quotation.itemCount ? null : quotation.pricedCount === 0 ? 'No prices yet' : `${quotation.pricedCount} of ${quotation.itemCount} items`;
  protected readonly rowKey = (quotation: QuotationSummary): number => quotation.id;
  protected readonly tone = (quotation: QuotationSummary) => (quotation.isDeleted ? ('removed' as const) : null);

  // The RFQ and the supplier are searched, never all listed: the ones the address names are asked for by their ids.
  protected readonly rfqId = computed(() => idOf(this.query.filters.rfqId()));
  protected readonly supplierId = computed(() => idOf(this.query.filters.supplierId()));
  protected readonly findRfqs = this.choices.findRfqs;
  protected readonly rfqById = this.choices.rfqById;
  protected readonly findSuppliers: LookupSearch<number> = (term) => this.choices.findSuppliers(term);
  protected readonly supplierById = this.choices.supplierById;

  private readonly actions = new WeakMap<QuotationSummary, readonly RowAction[]>();

  /** When something last came from the supplier, by the person's own clock: the day, and the time under it. Nothing while nothing has. */
  protected received({ receivedAt }: QuotationSummary): { readonly day: string; readonly time: string } | null {
    const came = toInstant(receivedAt);
    return came === null ? null : { day: formatDate(localDay(came)), time: localTime(came) };
  }

  /** What a row offers; the same array for the same row, which is what `erp-row-actions` wants. The server refuses what the person may not do, whatever the row shows. */
  protected actionsOf(quotation: QuotationSummary): readonly RowAction[] {
    let actions = this.actions.get(quotation);
    if (actions === undefined) {
      const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
      actions = quotation.isDeleted
        ? [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.permissions.restore }]
        : [
            view,
            { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit },
            { id: 'delete', label: 'Delete', icon: 'trash-2', permission: this.permissions.delete, tone: 'danger' },
          ];
      this.actions.set(quotation, actions);
    }
    return actions;
  }

  protected filterBy(name: 'rfqId' | 'supplierId', id: number | null): void {
    this.query.setFilter(name, id === null ? '' : String(id));
  }

  protected act(id: string, quotation: QuotationSummary): void {
    switch (id) {
      case 'view':
        this.records.view(quotation.id);
        break;
      case 'edit':
        this.records.edit(quotation.id);
        break;
      default:
        void this.list.run(id as RowCommand, quotation);
    }
  }
}
