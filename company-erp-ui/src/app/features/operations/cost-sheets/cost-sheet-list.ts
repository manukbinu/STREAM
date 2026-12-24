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
import { amountWords, totalWords } from '../price-comparisons/comparison-models';
import { RfqsApi } from '../rfqs/rfqs-api';
import { versionName } from '../supplier-quotations/quotation-models';
import { CostSheetAddDialog } from './cost-sheet-add-dialog';
import { costSheetModal } from './cost-sheet-modal';
import { COST_SHEET_STATUSES, costSheetStatus, type CostSheetDetail, type CostSheetSummary } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

/** The values of the status filter, as the server spells them: everything not deleted, each status on its own, and the deleted ones. */
const STATUS_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All (not deleted)' },
  ...Object.entries(COST_SHEET_STATUSES).map(([value, { label }]) => ({ value, label })),
  { value: 'deleted', label: 'Deleted' },
];
const STATUS_VALUES = STATUS_OPTIONS.map((option) => option.value);

/**
 * The cost sheets of the branch the person works in, or of every branch they may use while none is chosen (docs/adr/0070). One belongs to the branch of its RFQ, so adding one needs no branch to be
 * chosen: the RFQ is asked for, and the cost sheet opens. The figures of one that can be changed are what its price comparison says now; those of a submitted or approved one are what was kept.
 */
@Component({
  selector: 'erp-cost-sheet-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Lookup, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './cost-sheet-list.html',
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
export class CostSheetList {
  private readonly api = inject(CostSheetsApi);
  private readonly rfqs = inject(RfqsApi);
  private readonly modals = inject(ModalService);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.costSheet;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();
  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['number', 'rfq', 'status', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_VALUES }, rfqId: { default: '', numeric: true }, customerId: { default: '', numeric: true } },
  });
  protected readonly list = injectRecordList<CostSheetSummary>({
    api: this.api,
    query: this.query,
    noun: 'cost sheet',
    nameOf: (sheet) => sheet.number,
    // Another company, or another branch, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(costSheetModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly status = costSheetStatus;
  protected readonly versionName = versionName;
  protected readonly amount = (value: number | null, sheet: CostSheetSummary): string => (value === null ? '' : amountWords(value, sheet.decimals));
  protected readonly total = (sheet: CostSheetSummary): string | null => (sheet.total === null ? null : totalWords(sheet.total, sheet));
  protected readonly rowKey = (sheet: CostSheetSummary): number => sheet.id;
  protected readonly tone = (sheet: CostSheetSummary) => (sheet.isDeleted ? ('removed' as const) : null);

  // The RFQ is searched, never all listed: the one the address names is asked for by its id. The customers are the ones an RFQ can be for.
  protected readonly rfqId = computed(() => (this.query.filters.rfqId() === '' ? null : Number(this.query.filters.rfqId())));
  protected readonly findRfqs = this.api.findCostedRfqs;
  protected readonly rfqById = this.api.rfqById;
  private readonly customers = rxResource({
    params: () => (this.hasCompany() ? this.context.key() : undefined),
    stream: () => this.rfqs.customers().pipe(catchError(() => of([]))),
  });
  protected readonly customerOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All customers' },
    ...(this.customers.hasValue() ? this.customers.value() : []).map((customer) => ({ value: String(customer.id), label: `${customer.code} — ${customer.name}` })),
  ]);

  private readonly actions = new WeakMap<CostSheetSummary, readonly RowAction[]>();

  /**
   * What a row offers; the same array for the same row, which is what `erp-row-actions` wants. One that is waiting for approval or approved stays as it is until it is taken back in its own window,
   * so it has neither Edit nor Delete here. The server refuses what the person may not do, whatever the row shows.
   */
  protected actionsOf(sheet: CostSheetSummary): readonly RowAction[] {
    let actions = this.actions.get(sheet);
    if (actions === undefined) {
      const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
      actions = sheet.isDeleted
        ? [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.permissions.restore }]
        : sheet.status === 'draft' || sheet.status === 'returned'
          ? [
              view,
              { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit },
              { id: 'delete', label: 'Delete', icon: 'trash-2', permission: this.permissions.delete, tone: 'danger' },
            ]
          : [view];
      this.actions.set(sheet, actions);
    }
    return actions;
  }

  protected filterByRfq(id: number | null): void {
    this.query.setFilter('rfqId', id === null ? '' : String(id));
  }

  /** Asks which RFQ, and opens the cost sheet that was made for it. */
  protected async add(): Promise<void> {
    const dialog = this.modals.open<CostSheetAddDialog, CostSheetDetail>(CostSheetAddDialog, { title: 'New cost sheet', mode: 'create', size: 'md' });
    const made = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (made !== undefined) {
      this.list.reload();
      this.records.edit(made.id);
    }
  }

  protected act(id: string, sheet: CostSheetSummary): void {
    switch (id) {
      case 'view':
        this.records.view(sheet.id);
        break;
      case 'edit':
        this.records.edit(sheet.id);
        break;
      default:
        void this.list.run(id as RowCommand, sheet);
    }
  }
}
