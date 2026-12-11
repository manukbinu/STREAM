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
import { supplierModal } from './supplier-modal';
import type { SupplierSummary } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

/** Suppliers: those of the working company that the person may see, which depends on whether the company keeps them branch-wise. */
@Component({
  selector: 'erp-supplier-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './supplier-list.html',
})
export class SupplierList {
  private readonly api = inject(SuppliersApi);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly countries = inject(CountryDirectory);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.supplier;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly hasBranch = computed(() => this.context.selection().branchId !== null);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'code', direction: 'asc' },
    sortKeys: ['code', 'name', 'countryCode', 'taxNumber', 'isActive'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES }, countryCode: { default: '' } },
  });
  protected readonly list = injectRecordList<SupplierSummary>({
    api: this.api,
    query: this.query,
    noun: 'supplier',
    nameOf: (supplier) => supplier.name,
    // Another company, or another branch when suppliers are branch-wise, is another list.
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(supplierModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly countryOptions = computed<readonly SelectOption<string>[]>(() => [{ value: '', label: 'All countries' }, ...this.countries.options()]);
  protected readonly status = recordStatus;
  protected readonly country = (supplier: SupplierSummary): string => this.countries.nameOf(supplier.countryCode);
  protected readonly rowKey = (supplier: SupplierSummary): number => supplier.id;
  protected readonly tone = (supplier: SupplierSummary) => (supplier.isDeleted ? ('removed' as const) : supplier.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  constructor() {
    this.countries.reload();
  }

  protected act(id: string, supplier: SupplierSummary): void {
    switch (id) {
      case 'view':
        this.records.view(supplier.id);
        break;
      case 'edit':
        this.records.edit(supplier.id);
        break;
      case 'deactivate':
        void this.deactivate(supplier);
        break;
      default:
        void this.list.run(id as RowCommand, supplier);
    }
  }

  /** Switching a supplier off asks why, and keeps the answer with the supplier. */
  private async deactivate(supplier: SupplierSummary): Promise<void> {
    const reason = await this.confirm.askReason({
      title: 'Deactivate supplier?',
      message: `${supplier.name} will be marked inactive. Say why; the reason is kept with the supplier.`,
      label: 'Reason',
      confirmLabel: 'Deactivate',
      maxLength: 500,
    });
    if (reason === null) {
      return;
    }

    try {
      await firstValueFrom(this.api.deactivateFor(supplier.id, reason.trim()));
      this.notifications.success(`${supplier.name} switched off.`);
      this.list.reload();
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
    }
  }
}
