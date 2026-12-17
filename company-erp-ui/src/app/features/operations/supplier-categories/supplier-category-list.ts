import { Component, computed, inject } from '@angular/core';
import { WorkingContextStore } from '@erp/core';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, injectEmptyText, injectRecordList, recordStatus, rowActionsFor, type RowCommand } from '@erp/core/records';
import {
  AddButton,
  Button,
  DataCell,
  DataColumn,
  DataTable,
  EmptyState,
  FilterBar,
  ListPage,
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
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { isManufacturerCategory } from './manufacturer-category';
import { supplierCategoryModal } from './supplier-category-modal';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

/** Supplier categories: the kinds of supplier a company deals with. */
@Component({
  selector: 'erp-supplier-category-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './supplier-category-list.html',
})
export class SupplierCategoryList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.supplierCategory;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<SupplierCategory>({
    api: inject(SupplierCategoriesApi),
    query: this.query,
    noun: 'supplier category',
    nameOf: (row) => row.name,
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(supplierCategoryModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: SupplierCategory): number => row.id;
  protected readonly tone = (row: SupplierCategory) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  private readonly rowActions = rowActionsFor(this.permissions);
  /** A manufacturer is a supplier of the Manufacturer category, so that category can be neither deleted nor deactivated. */
  private readonly withoutDelete = new WeakMap<object, readonly RowAction[]>();
  protected readonly actionsOf = (row: SupplierCategory): readonly RowAction[] => {
    const actions = this.rowActions(row);
    if (!isManufacturerCategory(row)) {
      return actions;
    }
    let kept = this.withoutDelete.get(row);
    if (kept === undefined) {
      kept = actions.filter((action) => action.id !== 'delete' && action.id !== 'deactivate');
      this.withoutDelete.set(row, kept);
    }
    return kept;
  };

  protected act(id: string, row: SupplierCategory): void {
    switch (id) {
      case 'view':
        this.records.view(row.id);
        break;
      case 'edit':
        this.records.edit(row.id);
        break;
      default:
        void this.list.run(id as RowCommand, row);
    }
  }
}
