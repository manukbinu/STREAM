import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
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
  Tooltip,
  injectListQuery,
  injectRecordRouting,
  type SelectOption,
} from '@erp/ui';
import { catchError, of } from 'rxjs';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { groupLabel } from '../product-groups/product-group-models';
import { companyScope } from '../record-parts/company-scope';
import { itemModal } from './item-modal';
import { makersCell, type ItemSummary } from './item-models';
import { ItemsApi } from './items-api';

/** Items: the ones of the working company. They belong to the company, so no branch has to be chosen to add one. */
@Component({
  selector: 'erp-item-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge, Tooltip],
  templateUrl: './item-list.html',
  styleUrl: './item-list.scss',
})
export class ItemList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.item;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  private readonly api = inject(ItemsApi);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();

  protected readonly query = injectListQuery({
    defaultSort: { by: 'code', direction: 'asc' },
    sortKeys: ['code', 'productGroupCode', 'adnocMaterialNumber', 'name', 'manufacturerPartNumber', 'isActive'],
    filters: {
      status: { default: 'all', values: STATUS_FILTER_VALUES },
      productGroupId: { default: '', numeric: true },
    },
  });
  protected readonly list = injectRecordList<ItemSummary>({
    api: this.api,
    query: this.query,
    noun: 'item',
    nameOf: (row) => row.name,
    // Another company is another list; a branch makes no difference to what a company's items are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(itemModal, { onSaved: () => this.list.reload() });

  /** The groups the list can be narrowed to, read again when the person works somewhere else. A main group holds the items of its sub groups too. */
  private readonly groups = rxResource({
    params: () => this.context.selection().companyId ?? undefined,
    stream: () => this.api.productGroups().pipe(catchError(() => of([]))),
  });
  protected readonly groupOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All groups' },
    ...(this.groups.hasValue() ? this.groups.value() : []).map((group) => ({
      value: String(group.id),
      label: groupLabel(group),
      description: group.mainGroup === null ? undefined : groupLabel(group.mainGroup),
    })),
  ]);

  protected readonly groupText = groupLabel;
  protected readonly makersOf = makersCell;
  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: ItemSummary): number => row.id;
  protected readonly tone = (row: ItemSummary) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  protected act(id: string, row: ItemSummary): void {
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
