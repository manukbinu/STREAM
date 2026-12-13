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
  ExportMenu,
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
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { companyScope } from '../record-parts/company-scope';
import { ItemCategoriesApi } from './item-categories-api';
import { itemCategoryModal } from './item-category-modal';
import type { ItemCategory } from './item-category-models';

/** Item categories: the ones of the working company. They belong to the company, so no branch has to be chosen to add one. */
@Component({
  selector: 'erp-item-category-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './item-category-list.html',
})
export class ItemCategoryList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.itemCategory;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  /** What a print or an export of the list is asked of. */
  protected readonly address = inject(ItemCategoriesApi).address();

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['name', 'isActive'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<ItemCategory>({
    api: inject(ItemCategoriesApi),
    query: this.query,
    noun: 'item category',
    nameOf: (row) => row.name,
    // Another company is another list; a branch makes no difference to what a company's categories are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(itemCategoryModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: ItemCategory): number => row.id;
  protected readonly tone = (row: ItemCategory) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  protected act(id: string, row: ItemCategory): void {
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
