import { Component, inject } from '@angular/core';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge, injectListQuery, injectRecordRouting, type SelectOption } from '@erp/ui';
import { injectEmptyText } from '../data/empty-text';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { CompaniesApi } from './companies-api';
import { companyModal } from './company-modal';
import type { CompanySummary } from './company-models';

/**
 * Companies: the list, and the record modal over it (docs/adr/0028). A person sees the companies in their scope (the first administrator, all of
 * them); adding, changing, switching on and off, deleting and restoring are each a permission of their own.
 */
@Component({
  selector: 'erp-company-list',
  imports: [AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './company-list.html',
})
export class CompanyList {
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.company;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'legalName', 'countryCode', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  private readonly context = inject(WorkingContextStore);
  protected readonly list = injectRecordList<CompanySummary>({
    api: inject(CompaniesApi),
    query: this.query,
    noun: 'company',
    nameOf: (company) => company.name,
    // A company that is added, switched off or deleted changes what the header offers.
    changed: () => this.context.refreshSoon(),
  });
  protected readonly records = injectRecordRouting(companyModal, {
    onSaved: () => {
      this.list.reload();
      this.context.refreshSoon();
    },
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  private readonly countries = inject(CountryDirectory);
  protected readonly country = (company: CompanySummary): string => this.countries.nameOf(company.countryCode);
  protected readonly rowKey = (company: CompanySummary): number => company.id;
  protected readonly tone = (company: CompanySummary) => (company.isDeleted ? ('removed' as const) : company.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  constructor() {
    this.countries.reload();
  }

  protected act(id: string, company: CompanySummary): void {
    switch (id) {
      case 'view':
        this.records.view(company.id);
        break;
      case 'edit':
        this.records.edit(company.id);
        break;
      default:
        void this.list.run(id as RowCommand, company);
    }
  }
}
