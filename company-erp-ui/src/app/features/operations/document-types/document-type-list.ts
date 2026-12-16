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
import { documentTypeModal } from './document-type-modal';
import type { DocumentType } from './document-type-models';
import { DocumentTypesApi } from './document-types-api';

/** Document types: the kinds of document that are kept with a record. */
@Component({
  selector: 'erp-document-type-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './document-type-list.html',
})
export class DocumentTypeList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = OPERATIONS_PERMISSIONS.documentType;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly hasBranch = computed(() => this.context.selection().branchId !== null);

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['name', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<DocumentType>({
    api: inject(DocumentTypesApi),
    query: this.query,
    noun: 'document type',
    nameOf: (row) => row.name,
    scope: () => (this.context.selection().companyId === null ? null : this.context.key()),
  });
  protected readonly records = injectRecordRouting(documentTypeModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: DocumentType): number => row.id;
  protected readonly tone = (row: DocumentType) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  protected act(id: string, row: DocumentType): void {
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
