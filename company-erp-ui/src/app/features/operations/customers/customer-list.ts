import { Component, computed, inject } from '@angular/core';
import { ApiError, CountryDirectory, WorkingContextStore } from '@erp/core';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, injectEmptyText, injectRecordList, recordStatus, rowActionsFor, type RowCommand } from '@erp/core/records';
import {
  AddButton,
  Button,
  ConfirmService,
  DataCell,
  DataColumn,
  DataTable,
  EmptyState,
  FilterBar,
  ListPage,
  NEWEST_FIRST,
  NotificationService,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  injectListQuery,
  injectRecordRouting,
  type SelectOption,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { customerModal } from './customer-modal';
import type { CustomerSummary } from './customer-models';
import { CustomersApi } from './customers-api';

/** Customers: those of the working company that the person may see, which depends on whether the company keeps them branch-wise. */
@Component({
  selector: 'erp-customer-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './customer-list.html',
})
export class CustomerList {
  private readonly api = inject(CustomersApi);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly countries = inject(CountryDirectory);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.customer;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly hasBranch = computed(() => this.context.selection().branchId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'countryCode', 'taxNumber', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES }, countryCode: { default: '' } },
  });
  protected readonly list = injectRecordList<CustomerSummary>({
    api: this.api,
    query: this.query,
    noun: 'customer',
    nameOf: (customer) => customer.name,
    // Another company, or another branch when customers are branch-wise, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(customerModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly countryOptions = computed<readonly SelectOption<string>[]>(() => [{ value: '', label: 'All countries' }, ...this.countries.options()]);
  protected readonly status = recordStatus;
  protected readonly country = (customer: CustomerSummary): string => this.countries.nameOf(customer.countryCode);
  protected readonly rowKey = (customer: CustomerSummary): number => customer.id;
  protected readonly tone = (customer: CustomerSummary) => (customer.isDeleted ? ('removed' as const) : customer.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  constructor() {
    this.countries.reload();
  }

  protected act(id: string, customer: CustomerSummary): void {
    switch (id) {
      case 'view':
        this.records.view(customer.id);
        break;
      case 'edit':
        this.records.edit(customer.id);
        break;
      case 'deactivate':
        void this.deactivate(customer);
        break;
      default:
        void this.list.run(id as RowCommand, customer);
    }
  }

  /** Switching a customer off asks why, and keeps the answer with the customer. */
  private async deactivate(customer: CustomerSummary): Promise<void> {
    const reason = await this.confirm.askReason({
      title: 'Deactivate customer?',
      message: `${customer.name} will be marked inactive. Say why; the reason is kept with the customer.`,
      label: 'Reason',
      confirmLabel: 'Deactivate',
      maxLength: 500,
    });
    if (reason === null) {
      return;
    }

    try {
      await firstValueFrom(this.api.deactivateFor(customer.id, reason.trim()));
      this.notifications.success(`${customer.name} switched off.`);
      this.list.reload();
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
    }
  }
}
