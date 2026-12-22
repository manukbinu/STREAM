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
import { productCertificateModal } from './product-certificate-modal';
import { groupSummary, type GroupSummary, type ProductCertificate } from './product-certificate-models';
import { ProductCertificatesApi } from './product-certificates-api';

/** Product certificates: the ones of the working company. They belong to the company, so no branch has to be chosen to add one. */
@Component({
  selector: 'erp-product-certificate-list',
  imports: [AddButton, Button, DataCell, DataColumn, DataTable, EmptyState, ExportMenu, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './product-certificate-list.html',
  styles: `
    .groups {
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .more {
      color: var(--erp-color-text-muted);
    }
  `,
})
export class ProductCertificateList {
  protected readonly context = inject(WorkingContextStore);
  protected readonly permissions = PROCUREMENT_PERMISSIONS.productCertificate;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);

  /** What a print or an export of the list is asked of. */
  protected readonly address = inject(ProductCertificatesApi).address();

  protected readonly query = injectListQuery({
    defaultSort: NEWEST_FIRST,
    sortKeys: ['code', 'name', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<ProductCertificate>({
    api: inject(ProductCertificatesApi),
    query: this.query,
    noun: 'product certificate',
    nameOf: (row) => row.name,
    // Another company is another list; a branch makes no difference to what a company's certificates are.
    scope: companyScope(this.context),
  });
  protected readonly records = injectRecordRouting(productCertificateModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (row: ProductCertificate): number => row.id;
  protected readonly tone = (row: ProductCertificate) => (row.isDeleted ? ('removed' as const) : row.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);
  /** What a row is for: its main groups, or "Every product" for one that names no group at all. */
  protected readonly mainGroupsOf = (row: ProductCertificate): GroupSummary =>
    row.mainGroups.length === 0 && row.subGroups.length === 0 ? { shown: ['Every product'], more: 0 } : groupSummary(row.mainGroups);
  protected readonly subGroupsOf = (row: ProductCertificate): GroupSummary => groupSummary(row.subGroups);

  protected act(id: string, row: ProductCertificate): void {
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
