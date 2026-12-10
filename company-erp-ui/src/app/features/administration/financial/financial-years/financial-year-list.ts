import { Component, computed, inject } from '@angular/core';
import { WorkingContextStore } from '@erp/core';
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
  formatDate,
  injectListQuery,
  injectRecordRouting,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { injectEmptyText } from '../../data/empty-text';
import { injectRecordList, type RowCommand } from '../../data/record-list';
import { rowActionsFor } from '../../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { LIFECYCLE_STATUSES, blockedBecauseOf, lifecycleBadge, lifecycleRowActions, type LifecycleActionId } from '../lifecycle';
import { injectLifecycleCommands } from '../lifecycle-commands';
import { financialYearModal } from './financial-year-modal';
import type { FinancialYearSummary } from './financial-year-models';
import { FinancialYearsApi } from './financial-years-api';

const LIFECYCLE_OPTIONS: readonly SelectOption<string>[] = [{ value: '', label: 'Any' }, ...LIFECYCLE_STATUSES.map((status) => ({ value: status, label: status }))];

/** The row's way to its periods: the record opens on its Periods tab. For a person who may see periods. */
const PERIODS: RowAction = { id: 'periods', label: 'Periods', icon: 'calendar', permission: ADMINISTRATION_PERMISSIONS.financialPeriod.view };

/**
 * Financial years: the years of the company the person is working in, and the record modal over them (docs/adr/0028). A year is opened, closed, locked
 * and reopened here, by a person who holds the permission for it, as in its record; what the status does not allow is not offered, and what is offered
 * and refused (a year whose periods are not all closed cannot close) is the server's words in a toast.
 *
 * With no company chosen there is nothing to list, and the screen says so and offers to choose one.
 */
@Component({
  selector: 'erp-financial-year-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './financial-year-list.html',
})
export class FinancialYearList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.financialYear;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly companyName = computed(() => this.context.company()?.name ?? null);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'startDate', direction: 'desc' },
    sortKeys: ['code', 'name', 'startDate', 'endDate', 'status', 'isActive'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES }, lifecycle: { values: LIFECYCLE_STATUSES } },
  });
  protected readonly list = injectRecordList<FinancialYearSummary>({
    api: inject(FinancialYearsApi),
    query: this.query,
    noun: 'year',
    nameOf: (year) => year.name,
    // The years of one company: another company is another list, and nothing is asked until there is one.
    scope: () => (this.hasCompany() ? this.context.key() : null),
    // A year that is switched off or deleted changes what the header offers.
    changed: () => this.heardOfIt(),
  });
  private readonly lifecycle = injectLifecycleCommands({
    api: inject(FinancialYearsApi),
    noun: 'year',
    changed: () => {
      this.list.reload();
      this.heardOfIt();
    },
    stale: () => this.list.reload(),
  });
  protected readonly records = injectRecordRouting(financialYearModal, {
    onSaved: () => {
      this.list.reload();
      this.heardOfIt();
    },
    parameters: ['tab'],
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly lifecycleOptions = LIFECYCLE_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly stands = lifecycleBadge;
  protected readonly date = (value: string): string => formatDate(value);
  protected readonly rowKey = (year: FinancialYearSummary): number => year.id;
  protected readonly tone = (year: FinancialYearSummary) => (year.isDeleted ? ('removed' as const) : year.isActive ? null : ('muted' as const));
  private readonly actions = rowActionsFor(this.permissions);

  protected actionsOf(year: FinancialYearSummary): readonly RowAction[] {
    return this.actions(year, { extra: [PERIODS, ...lifecycleRowActions(year.status, this.permissions)], ...blockedBecauseOf(year.status, 'year') });
  }

  protected act(id: string, year: FinancialYearSummary): void {
    switch (id) {
      case 'view':
        this.records.view(year.id);
        break;
      case 'edit':
        this.records.edit(year.id);
        break;
      case 'periods':
        this.records.view(year.id, { tab: 'periods' });
        break;
      case 'open':
      case 'close':
      case 'lock':
      case 'reopen':
        void this.lifecycle.run(id as LifecycleActionId, year);
        break;
      default:
        void this.list.run(id as RowCommand, year);
    }
  }

  /** The header's chip shows the new status (the lists are read again now, and again as a change travels), and a year that was switched off goes from it. */
  private heardOfIt(): void {
    void this.context.refreshNow();
    this.context.refreshSoon();
  }
}
