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
import { injectYearChoices } from '../year-choices';
import { financialPeriodModal } from './financial-period-modal';
import type { FinancialPeriodSummary } from './financial-period-models';
import { FinancialPeriodsApi } from './financial-periods-api';

const LIFECYCLE_OPTIONS: readonly SelectOption<string>[] = [{ value: '', label: 'Any' }, ...LIFECYCLE_STATUSES.map((status) => ({ value: status, label: status }))];

/** What the year filter says when it is not a year: every year. */
const ALL_YEARS = 'all';

/**
 * Financial periods: the periods of the company the person is working in, one year at a time (the year of the working context unless the person
 * chooses another, or all of them), and the record modal over them (docs/adr/0028). A period is opened, closed, locked and reopened here, by a
 * person who holds the permission for it, as in its record; what the status does not allow is not offered.
 *
 * With no company chosen there is nothing to list, and the screen says so and offers to choose one.
 */
@Component({
  selector: 'erp-financial-period-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './financial-period-list.html',
})
export class FinancialPeriodList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.financialPeriod;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly companyName = computed(() => this.context.company()?.name ?? null);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'sequenceNumber', direction: 'asc' },
    sortKeys: ['sequenceNumber', 'code', 'name', 'startDate', 'endDate', 'status', 'isActive'],
    filters: {
      status: { default: 'all', values: STATUS_FILTER_VALUES },
      lifecycle: { values: LIFECYCLE_STATUSES },
      // A year's id, or `all`. Nothing in the address means the year the person works in.
      year: {},
    },
  });

  private readonly years = injectYearChoices();

  /** The year whose periods are listed: what the address says if it is a year of this company, else the year of the working context, else every year. */
  private readonly yearChoice = computed<number | typeof ALL_YEARS>(() => {
    const written = this.query.filters.year();
    if (written === ALL_YEARS) {
      return ALL_YEARS;
    }

    const asked = /^\d{1,15}$/.test(written) ? Number(written) : null;
    if (asked !== null && this.years().some((year) => year.id === asked)) {
      return asked;
    }
    return this.context.year()?.id ?? ALL_YEARS;
  });

  protected readonly yearOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: ALL_YEARS, label: 'All years' },
    ...this.years().map((year) => ({ value: String(year.id), label: year.name, description: year.status === null ? year.code : `${year.code} · ${year.status}` })),
  ]);
  protected readonly yearValue = computed(() => String(this.yearChoice()));

  /** What the list asks the API for: the address's page, sort, search and filters, with the year as the API names it. */
  private readonly params = computed(() => {
    // The address's own `year` is not the API's: it is `financialYearId`, or nothing for every year.
    const params = { ...(this.query.params() as Record<string, string | number>) };
    delete params['year'];
    const year = this.yearChoice();
    return year === ALL_YEARS ? params : { ...params, financialYearId: year };
  });

  protected readonly list = injectRecordList<FinancialPeriodSummary>({
    api: inject(FinancialPeriodsApi),
    query: { params: this.params, clampPage: (pageCount) => this.query.clampPage(pageCount) },
    noun: 'period',
    nameOf: (period) => period.name,
    // The periods of one company: another company is another list, and nothing is asked until there is one.
    scope: () => (this.hasCompany() ? this.context.key() : null),
    // A period that is switched off or deleted changes what the header offers.
    changed: () => this.heardOfIt(),
  });
  private readonly lifecycle = injectLifecycleCommands({
    api: inject(FinancialPeriodsApi),
    noun: 'period',
    changed: () => {
      this.list.reload();
      this.heardOfIt();
    },
    stale: () => this.list.reload(),
  });
  protected readonly records = injectRecordRouting(financialPeriodModal, {
    onSaved: () => {
      this.list.reload();
      this.heardOfIt();
    },
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly lifecycleOptions = LIFECYCLE_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly stands = lifecycleBadge;
  protected readonly date = (value: string): string => formatDate(value);
  protected readonly rowKey = (period: FinancialPeriodSummary): number => period.id;
  protected readonly tone = (period: FinancialPeriodSummary) => (period.isDeleted ? ('removed' as const) : period.isActive ? null : ('muted' as const));
  private readonly actions = rowActionsFor(this.permissions);

  protected actionsOf(period: FinancialPeriodSummary): readonly RowAction[] {
    return this.actions(period, { extra: lifecycleRowActions(period.status, this.permissions), ...blockedBecauseOf(period.status, 'period') });
  }

  protected act(id: string, period: FinancialPeriodSummary): void {
    switch (id) {
      case 'view':
        this.records.view(period.id);
        break;
      case 'edit':
        this.records.edit(period.id);
        break;
      case 'open':
      case 'close':
      case 'lock':
      case 'reopen':
        void this.lifecycle.run(id as LifecycleActionId, period);
        break;
      default:
        void this.list.run(id as RowCommand, period);
    }
  }

  /** The header's chip shows the new status (the lists are read again now, and again as a change travels), and a period that was switched off goes from it. */
  private heardOfIt(): void {
    void this.context.refreshNow();
    this.context.refreshSoon();
  }
}
