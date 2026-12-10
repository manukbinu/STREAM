import { Component, computed, inject } from '@angular/core';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import {
  AddButton,
  Button,
  DataCell,
  DataColumn,
  DataTable,
  EmptyState,
  FilterBar,
  ListPage,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  injectListQuery,
  injectRecordRouting,
  type SelectOption,
} from '@erp/ui';
import { injectEmptyText } from '../data/empty-text';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { BranchesApi } from './branches-api';
import { branchModal } from './branch-modal';
import type { BranchSummary } from './branch-models';

/**
 * Branches: the branches of the company the person is working in. With no company chosen there is nothing to list, and the screen says so and
 * offers to choose one; when the company is changed, the list is the new company's and the old rows are gone at once.
 */
@Component({
  selector: 'erp-branch-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './branch-list.html',
})
export class BranchList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.branch;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly companyName = computed(() => this.context.company()?.name ?? null);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'city', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<BranchSummary>({
    api: inject(BranchesApi),
    query: this.query,
    noun: 'branch',
    nameOf: (branch) => branch.name,
    // The branches of one company: another company is another list, and nothing is asked until there is one.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
    // A branch that is added, switched off or deleted changes what the header offers.
    changed: () => this.context.refreshSoon(),
  });
  protected readonly records = injectRecordRouting(branchModal, {
    onSaved: () => {
      this.list.reload();
      this.context.refreshSoon();
    },
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  private readonly countries = inject(CountryDirectory);
  protected readonly country = (branch: BranchSummary): string => this.countries.nameOf(branch.countryCode);
  protected readonly rowKey = (branch: BranchSummary): number => branch.id;
  protected readonly tone = (branch: BranchSummary) => (branch.isDeleted ? ('removed' as const) : branch.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  constructor() {
    this.countries.reload();
  }

  protected act(id: string, branch: BranchSummary): void {
    switch (id) {
      case 'view':
        this.records.view(branch.id);
        break;
      case 'edit':
        this.records.edit(branch.id);
        break;
      default:
        void this.list.run(id as RowCommand, branch);
    }
  }
}
