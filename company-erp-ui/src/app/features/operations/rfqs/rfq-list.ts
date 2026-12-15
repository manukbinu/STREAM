import { Component, DestroyRef, computed, inject } from '@angular/core';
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
  ImportButton,
  ListPage,
  ModalService,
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
import { RfqImportDialog } from './rfq-import-dialog';
import { rfqModal } from './rfq-modal';
import { RfqNewItems } from './rfq-new-items';
import { RFQ_SORT_KEYS, RFQ_STATUS_LABELS, isChangeableStatus, rfqStatus, type RfqImportDetail, type RfqSummary } from './rfq-models';
import { RfqsApi } from './rfqs-api';

/** The values of the status filter, as the server spells them: everything not deleted, each status on its own, and the deleted ones. */
const STATUS_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All (not deleted)' },
  ...Object.entries(RFQ_STATUS_LABELS).map(([value, label]) => ({ value, label })),
  { value: 'deleted', label: 'Deleted' },
];
const STATUS_VALUES = STATUS_OPTIONS.map((option) => option.value);

/**
 * RFQs: the ones of the branch the person works in, or of every branch they may use while none is chosen. One is made in a branch, so adding
 * one needs a branch. A draft or a returned RFQ can be changed and deleted; any other is only looked at.
 */
@Component({
  selector: 'erp-rfq-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ImportButton, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './rfq-list.html',
})
export class RfqList {
  private readonly api = inject(RfqsApi);
  private readonly modals = inject(ModalService);
  private readonly newItems = inject(RfqNewItems);
  /** Whether the list is still on screen: an import that is being finished does not open windows for a screen that has gone. */
  private alive = true;
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.rfq;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly hasBranch = computed(() => this.context.selection().branchId !== null);

  // The newest number first. The server sorts by the number, the title, the status, who made it and when; not by the customer or the lines.
  protected readonly query = injectListQuery({
    defaultSort: { by: 'number', direction: 'desc' },
    sortKeys: RFQ_SORT_KEYS,
    filters: { status: { default: 'all', values: STATUS_VALUES }, customerId: { default: '', numeric: true } },
  });
  protected readonly list = injectRecordList<RfqSummary>({
    api: this.api,
    query: this.query,
    noun: 'RFQ',
    nameOf: (rfq) => rfq.number,
    // Another company, or another branch, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(rfqModal, { onSaved: () => this.list.reload() });

  /** The customers an RFQ can be filtered by, read again when the person works somewhere else. */
  private readonly customers = rxResource({
    params: () => (this.hasCompany() ? this.context.key() : undefined),
    stream: () => this.api.customers().pipe(catchError(() => of([]))),
  });
  protected readonly customerOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All customers' },
    ...(this.customers.hasValue() ? this.customers.value() : []).map((customer) => ({ value: String(customer.id), label: `${customer.code} — ${customer.name}` })),
  ]);

  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly status = rfqStatus;
  protected readonly rowKey = (rfq: RfqSummary): number => rfq.id;
  protected readonly tone = (rfq: RfqSummary) => (rfq.isDeleted ? ('removed' as const) : null);

  private readonly actions = new WeakMap<RfqSummary, readonly RowAction[]>();

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.alive = false));
  }

  /**
   * What a row offers: View always; Edit and Delete only while it is a draft or has been returned, except that Edit is offered for one that is waiting, approved or sent as
   * well, because its technical details, its bidder ICV and its principal documents can still be changed (docs/adr/0059); a deleted one offers Restore. The same array
   * for the same row, which is what `erp-row-actions` wants. The server refuses what the person may not do, whatever the row shows.
   */
  protected actionsOf(rfq: RfqSummary): readonly RowAction[] {
    let actions = this.actions.get(rfq);
    if (actions === undefined) {
      const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
      if (rfq.isDeleted) {
        actions = [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.permissions.restore }];
      } else if (isChangeableStatus(rfq.status)) {
        actions = [
          view,
          { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit },
          { id: 'delete', label: 'Delete', icon: 'trash-2', permission: this.permissions.delete, tone: 'danger' },
        ];
      } else {
        actions = [view, { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit }];
      }
      this.actions.set(rfq, actions);
    }
    return actions;
  }

  /**
   * Makes an RFQ from the customer's own files. The window reads them and closes with the reading. The items the files name that the company does not have yet are
   * then made, one window after another, in the item's own window (`RfqNewItems`, docs/adr/0053), and the RFQ is opened for checking last, in the window every
   * RFQ opens in (`?edit=`), which says what the reading had to say.
   */
  protected async importFiles(): Promise<void> {
    const dialog = this.modals.open<RfqImportDialog, RfqImportDetail>(RfqImportDialog, { title: "Import RFQ from the customer's files", mode: 'create', size: 'auto' });
    const reading = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (reading === undefined) {
      return;
    }

    this.list.reload();
    if (reading.rfqId !== null) {
      try {
        await this.newItems.complete(reading.rfqId, () => this.alive);
      } catch {
        // What can be expected to go wrong is said by `RfqNewItems` itself. Whatever else does, the RFQ was made, and it opens all the same.
      }

      if (this.alive) {
        this.list.reload();
        this.records.edit(reading.rfqId);
      }
    }
  }

  protected act(id: string, rfq: RfqSummary): void {
    switch (id) {
      case 'view':
        this.records.view(rfq.id);
        break;
      case 'edit':
        this.records.edit(rfq.id);
        break;
      default:
        void this.list.run(id as RowCommand, rfq);
    }
  }
}
