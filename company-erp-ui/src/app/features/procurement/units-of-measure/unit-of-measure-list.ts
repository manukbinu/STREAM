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
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { companyScope } from '../record-parts/company-scope';
import { unitOfMeasureModal } from './unit-of-measure-modal';
import type { UnitOfMeasure } from './unit-of-measure-models';
import { UnitsOfMeasureApi } from './units-of-measure-api';

/** Units of measure: the ones of the working company. They belong to the company, so no branch has to be chosen to add one. */
@Component({
  selector: 'erp-unit-of-measure-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './unit-of-measure-list.html',
})
export class UnitOfMeasureList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.unitOfMeasure;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  /** What a print or an export of the list is asked of. */
  protected readonly address = inject(UnitsOfMeasureApi).address();

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<UnitOfMeasure>({
    api: inject(UnitsOfMeasureApi),
    query: this.query,
    noun: 'unit of measure',
    nameOf: (row) => row.name,
    // Another company is another list; a branch makes no difference to what a company's units are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(unitOfMeasureModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: UnitOfMeasure): number => row.id;
  protected readonly tone = (row: UnitOfMeasure) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);
  /** The other names of a row, on one line. */
  protected readonly otherNames = (row: UnitOfMeasure): string => row.aliases.join(', ');

  protected act(id: string, row: UnitOfMeasure): void {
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
