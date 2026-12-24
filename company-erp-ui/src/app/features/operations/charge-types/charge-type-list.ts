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
  type SelectOption,
} from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { chargeTypeModal } from './charge-type-modal';
import type { ChargeType } from './charge-type-models';
import { ChargeTypesApi } from './charge-types-api';

/** Charge types: what a charge of a cost sheet can be for (docs/adr/0070). One that a cost sheet uses cannot be deleted, and is made inactive instead. */
@Component({
  selector: 'erp-charge-type-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './charge-type-list.html',
})
export class ChargeTypeList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.chargeType;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<ChargeType>({
    api: inject(ChargeTypesApi),
    query: this.query,
    noun: 'charge type',
    nameOf: (row) => row.name,
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(chargeTypeModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: ChargeType): number => row.id;
  protected readonly tone = (row: ChargeType) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  protected act(id: string, row: ChargeType): void {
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
