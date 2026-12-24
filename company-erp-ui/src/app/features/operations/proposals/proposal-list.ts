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
  formatDate,
  injectListQuery,
  injectRecordRouting,
  localDay,
  toInstant,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { catchError, lastValueFrom, of } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { totalWords } from '../price-comparisons/comparison-models';
import { RfqsApi } from '../rfqs/rfqs-api';
import { versionName } from '../supplier-quotations/quotation-models';
import { ProposalAddDialog } from './proposal-add-dialog';
import { proposalModal } from './proposal-modal';
import { PROPOSAL_STATUSES, proposalStatus, sendingTrouble, type ProposalDetail, type ProposalSummary } from './proposal-models';
import { ProposalsApi } from './proposals-api';

/** The values of the status filter, as the server spells them: everything not deleted, each status on its own, and the deleted ones. */
const STATUS_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All (not deleted)' },
  ...Object.entries(PROPOSAL_STATUSES).map(([value, { label }]) => ({ value, label })),
  { value: 'deleted', label: 'Deleted' },
];
const STATUS_VALUES = STATUS_OPTIONS.map((option) => option.value);

/**
 * The proposals of the branch the person works in, or of every branch they may use while none is chosen (docs/adr/0071). One belongs to the branch of its RFQ, so adding one needs no branch to be chosen: the
 * RFQ is asked for, and the proposal opens.
 */
@Component({
  selector: 'erp-proposal-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Lookup, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './proposal-list.html',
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
export class ProposalList {
  private readonly api = inject(ProposalsApi);
  private readonly rfqs = inject(RfqsApi);
  private readonly modals = inject(ModalService);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.proposal;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();
  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['number', 'rfq', 'customerRfqNumber', 'sentAt', 'repliedAt', 'status', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_VALUES }, rfqId: { default: '', numeric: true }, customerId: { default: '', numeric: true } },
  });
  protected readonly list = injectRecordList<ProposalSummary>({
    api: this.api,
    query: this.query,
    noun: 'proposal',
    nameOf: (proposal) => proposal.number,
    // Another company, or another branch, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(proposalModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly status = proposalStatus;
  protected readonly versionName = versionName;
  protected readonly trouble = sendingTrouble;
  protected readonly total = (proposal: ProposalSummary): string | null => (proposal.total === null ? null : totalWords(proposal.total, proposal));
  protected readonly rowKey = (proposal: ProposalSummary): number => proposal.id;
  protected readonly tone = (proposal: ProposalSummary) => (proposal.isDeleted ? ('removed' as const) : null);

  // The RFQ is searched, never all listed: the one the address names is asked for by its id. The customers are the ones an RFQ can be for.
  protected readonly rfqId = computed(() => (this.query.filters.rfqId() === '' ? null : Number(this.query.filters.rfqId())));
  protected readonly findRfqs = this.api.findProposedRfqs;
  protected readonly rfqById = this.api.rfqById;
  private readonly customers = rxResource({
    params: () => (this.hasCompany() ? this.context.key() : undefined),
    stream: () => this.rfqs.customers().pipe(catchError(() => of([]))),
  });
  protected readonly customerOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All customers' },
    ...(this.customers.hasValue() ? this.customers.value() : []).map((customer) => ({ value: String(customer.id), label: `${customer.code} — ${customer.name}` })),
  ]);

  private readonly actions = new WeakMap<ProposalSummary, readonly RowAction[]>();

  /**
   * What a row offers; the same array for the same row, which is what `erp-row-actions` wants. One that has gone to the customer is only looked at, unless its mail came back and has to be put right; and it
   * can never be deleted. The server refuses what the person may not do, whatever the row shows.
   */
  protected actionsOf(proposal: ProposalSummary): readonly RowAction[] {
    let actions = this.actions.get(proposal);
    if (actions === undefined) {
      const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
      const isDraft = proposal.status === 'draft' && proposal.sending !== 'sending';
      actions = proposal.isDeleted
        ? [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.permissions.restore }]
        : [
            view,
            { id: 'edit', label: 'Edit', icon: 'pencil', permission: this.permissions.edit, hidden: !isDraft && !(proposal.status === 'sent' && proposal.sending === 'undelivered') },
            { id: 'delete', label: 'Delete', icon: 'trash-2', permission: this.permissions.delete, tone: 'danger', hidden: !isDraft || proposal.sentAt !== null },
          ];
      this.actions.set(proposal, actions);
    }
    return actions;
  }

  /** The day something happened, by the person's own clock. */
  protected day(moment: string | null): string {
    const when = toInstant(moment);
    return when === null ? '' : formatDate(localDay(when));
  }

  protected filterByRfq(id: number | null): void {
    this.query.setFilter('rfqId', id === null ? '' : String(id));
  }

  /** Asks which RFQ, and opens the proposal that was made for it. */
  protected async add(): Promise<void> {
    const dialog = this.modals.open<ProposalAddDialog, ProposalDetail>(ProposalAddDialog, { title: 'New proposal', mode: 'create', size: 'md' });
    const made = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (made !== undefined) {
      this.list.reload();
      this.records.edit(made.id);
    }
  }

  protected act(id: string, proposal: ProposalSummary): void {
    switch (id) {
      case 'view':
        this.records.view(proposal.id);
        break;
      case 'edit':
        this.records.edit(proposal.id);
        break;
      default:
        void this.list.run(id as RowCommand, proposal);
    }
  }
}
