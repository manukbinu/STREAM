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
  ImportButton,
  ListPage,
  ModalService,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  injectListQuery,
  injectRecordRouting,
  type SelectOption,
} from '@erp/ui';
import { catchError, lastValueFrom, of } from 'rxjs';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { companyScope } from '../record-parts/company-scope';
import { ProductGroupImportDialog } from './product-group-import-dialog';
import { LEVEL_FILTER_OPTIONS, LEVEL_FILTER_VALUES, LEVEL_LABELS, LEVEL_TONES, groupLabel, type ProductGroup, type ProductGroupImportResult } from './product-group-models';
import { productGroupModal } from './product-group-modal';
import { ProductGroupsApi } from './product-groups-api';

/** How much of a description a toast or a button's name carries. */
const NAME_LENGTH = 60;

/**
 * Product groups: the ones of the working company, as one list in the order of their numbers, which puts every sub group under its main group and every product
 * group under its sub group. They belong to the company, so no branch has to be chosen to add one. An Excel list of them is imported from here.
 */
@Component({
  selector: 'erp-product-group-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ImportButton, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './product-group-list.html',
})
export class ProductGroupList {
  private readonly api = inject(ProductGroupsApi);
  private readonly modals = inject(ModalService);
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.productGroup;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  /** What a print or an export of the list is asked of. */
  protected readonly address = this.api.address();

  protected readonly query = injectListQuery({
    defaultSort: { by: 'number', direction: 'asc' },
    sortKeys: ['number', 'description', 'level', 'isActive'],
    filters: {
      status: { default: 'all', values: STATUS_FILTER_VALUES },
      level: { default: 'all', values: LEVEL_FILTER_VALUES },
      mainGroupId: { default: '', numeric: true },
    },
  });
  protected readonly list = injectRecordList<ProductGroup>({
    api: this.api,
    query: this.query,
    noun: 'product group',
    nameOf: (row) => this.nameOf(row),
    // Another company is another list; a branch makes no difference to what a company's product groups are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(productGroupModal, { onSaved: () => this.changed() });

  /** The main groups the list can be narrowed to, read again when the person works somewhere else or the groups change. */
  private readonly mainGroups = rxResource({
    params: () => this.context.selection().companyId ?? undefined,
    stream: () => this.api.options('main').pipe(catchError(() => of([]))),
  });
  protected readonly mainGroupOptions = computed<readonly SelectOption<string>[]>(() => [
    { value: '', label: 'All main groups' },
    ...(this.mainGroups.hasValue() ? this.mainGroups.value() : []).map((group) => ({ value: String(group.id), label: groupLabel(group) })),
  ]);

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly levelOptions: readonly SelectOption<string>[] = LEVEL_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly labelOf = (level: ProductGroup['level']): string => LEVEL_LABELS[level];
  protected readonly toneOf = (level: ProductGroup['level']) => LEVEL_TONES[level];
  protected readonly rowKey = (row: ProductGroup): number => row.id;
  protected readonly tone = (row: ProductGroup) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  protected act(id: string, row: ProductGroup): void {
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

  /**
   * Opens the window that reads an Excel list and imports it. It closes with what was done (nothing, if it was dismissed), and then the list shows
   * the groups that were added or changed.
   */
  protected async importGroups(): Promise<void> {
    const dialog = this.modals.open<ProductGroupImportDialog, ProductGroupImportResult>(ProductGroupImportDialog, { title: 'Import product groups', mode: 'create', size: 'auto' });
    const result = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (result !== undefined) {
      this.changed();
    }
  }

  /** A group changed (or several): the rows are read again, and so are the main groups the list can be narrowed to. */
  private changed(): void {
    this.list.reload();
    this.mainGroups.reload();
  }

  /** What a group is called in a sentence ("Delete product group? 1010 — Hand tools disappears…"): its number and a short description. */
  private nameOf(row: ProductGroup): string {
    const text = row.description.length > NAME_LENGTH ? `${row.description.slice(0, NAME_LENGTH).trimEnd()}…` : row.description;
    return `${row.number} — ${text}`;
  }
}
