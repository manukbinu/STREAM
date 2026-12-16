import { Component, computed, inject } from '@angular/core';
import { CountryDirectory, EmirateDirectory, WorkingContextStore, manufacturerLabel } from '@erp/core';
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
import { manufacturerModal } from './manufacturer-modal';
import type { Manufacturer } from './manufacturer-models';
import { ManufacturersApi } from './manufacturers-api';

/** Manufacturers: the ones of the working company. They belong to the company, so no branch has to be chosen to add one. */
@Component({
  selector: 'erp-manufacturer-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './manufacturer-list.html',
})
export class ManufacturerList {
  private readonly countries = inject(CountryDirectory);
  private readonly emirates = inject(EmirateDirectory);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.manufacturer;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  /** What a print or an export of the list is asked of. */
  protected readonly address = inject(ManufacturersApi).address();

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'countryCode', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<Manufacturer>({
    api: inject(ManufacturersApi),
    query: this.query,
    noun: 'manufacturer',
    // Two manufacturers may go by one name when both have an ID, so a question or a message says which by its ID.
    nameOf: (row) => manufacturerLabel(row),
    // Another company is another list; a branch makes no difference to what a company's manufacturers are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(manufacturerModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly country = (row: Manufacturer): string => this.countries.nameOf(row.countryCode);
  /** The emirate of a row in words; empty for a manufacturer that has none. */
  protected readonly emirate = (row: Manufacturer): string => this.emirates.nameOf(row.emirateCode);
  /** What names a row to a person: its ID, then its name. */
  protected readonly label = (row: Manufacturer): string => manufacturerLabel(row);
  protected readonly rowKey = (row: Manufacturer): number => row.id;
  protected readonly tone = (row: Manufacturer) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);
  /** The other names of a row, on one line. */
  protected readonly otherNames = (row: Manufacturer): string => row.aliases.join(', ');

  constructor() {
    this.countries.reload();
  }

  protected act(id: string, row: Manufacturer): void {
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
