import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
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
  ModalService,
  NEWEST_FIRST,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  injectListQuery,
  injectRecordRouting,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { catchError, lastValueFrom, of } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { versionName } from '../supplier-quotations/quotation-models';
import { ComparisonAddDialog } from './comparison-add-dialog';
import { comparisonModal } from './comparison-modal';
import { COMPARISON_STATUSES, comparisonStatus, countWords, totalWords, type ComparisonDetail, type ComparisonSummary } from './comparison-models';
import { ComparisonsApi } from './comparisons-api';

/** The values of the status filter, as the server spells them: everything not deleted, each status on its own, and the deleted ones. */
const STATUS_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All (not deleted)' },
  ...Object.entries(COMPARISON_STATUSES).map(([value, { label }]) => ({ value, label })),
  { value: 'deleted', label: 'Deleted' },
];
const STATUS_VALUES = STATUS_OPTIONS.map((option) => option.value);

/**
 * The price comparisons of the branch the person works in, or of every branch they may use while none is chosen (docs/adr/0069). One belongs to the branch of its RFQ, so adding one needs no
 * branch to be chosen: the RFQ is asked for, and the comparison opens. The figures of a draft are what the suppliers quote now; those of a completed one are what was kept.
 */
@Component({
  selector: 'erp-comparison-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Lookup, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './comparison-list.html',
  styles: `
    .note {
      display: block;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .figure {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .chooser {
      inline-size: calc(var(--erp-space-16) * 3.5);
    }
  `,
})
export class ComparisonList {
  private readonly api = inject(ComparisonsApi);
  private readonly rfqs = inject(RfqsApi);
  private readonly modals = inject(ModalService);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.priceComparison;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();
  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['number', 'rfq', 'status', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_VALUES }, rfqId: { default: '', numeric: true }, customerId: { default: '', numeric: true } },
  });
  protected readonly list = injectRecordList<ComparisonSummary>({
    api: this.api,
    query: this.query,
    noun: 'price comparison',
    nameOf: (comparison) => comparison.number,
    // Another company, or another branch, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(comparisonModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly status = comparisonStatus;
  protected readonly versionName = versionName;
  protected readonly priced = (comparison: ComparisonSummary): string => countWords(comparison.offeredCount, comparison.itemCount);
  protected readonly total = (comparison: ComparisonSummary): string | null => (comparison.selectedTotal === null ? null : totalWords(comparison.selectedTotal, comparison));
  protected readonly rowKey = (comparison: ComparisonSummary): number => comparison.id;
  protected readonly tone = (comparison: ComparisonSummary) => (comparison.isDeleted ? ('removed' as const) : null);

  // The RFQ is searched, never all listed: the one the address names is asked for by its id. The customers are the ones an RFQ can be for.
  protected readonly rfqId = computed(() => (this.query.filters.rfqId() === '' ? null : Number(this.query.filters.rfqId())));
  protected readonly findRfqs = this.api.findComparedRfqs;
  protected readonly rfqById = this.api.rfqById;
  private readonly customers = rxResource({
    params: () => (this.hasCompany() ? this.context.key() : undefined),
    stream: () => this.rfqs.customers().pipe(catchError(() => of([]))),
  });
  protected readonly customerOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All customers' },
    ...(this.customers.hasValue() ? this.customers.value() : []).map((customer) => ({ value: String(customer.id), label: `${customer.code} — ${customer.name}` })),
  ]);

  private readonly actions = new WeakMap<ComparisonSummary, readonly RowAction[]>();

  /**
   * What a row offers; the same array for the same row, which is what `erp-row-actions` wants. A completed comparison stays as it is until it is taken back in its own window, so it has no Edit
   * here. The server refuses what the person may not do, whatever the row shows.
   */
  protected actionsOf(comparison: ComparisonSummary): readonly RowAction[] {
    let actions = this.actions.get(comparison);
    if (actions === undefined) {
      const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
      const edit: RowAction = { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit };
      const remove: RowAction = { id: 'delete', label: 'Delete', icon: 'trash-2', permission: this.permissions.delete, tone: 'danger' };
      actions = comparison.isDeleted
        ? [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.permissions.restore }]
        : comparison.status === 'draft'
          ? [view, edit, remove]
          : [view, remove];
      this.actions.set(comparison, actions);
    }
    return actions;
  }

  protected filterByRfq(id: number | null): void {
    this.query.setFilter('rfqId', id === null ? '' : String(id));
  }

  /** Asks which RFQ, and opens the comparison that was made for it. */
  protected async add(): Promise<void> {
    const dialog = this.modals.open<ComparisonAddDialog, ComparisonDetail>(ComparisonAddDialog, { title: 'New price comparison', mode: 'create', size: 'md' });
    const made = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (made !== undefined) {
      this.list.reload();
      this.records.edit(made.id);
    }
  }

  protected act(id: string, comparison: ComparisonSummary): void {
    switch (id) {
      case 'view':
        this.records.view(comparison.id);
        break;
      case 'edit':
        this.records.edit(comparison.id);
        break;
      default:
        void this.list.run(id as RowCommand, comparison);
    }
  }
}
