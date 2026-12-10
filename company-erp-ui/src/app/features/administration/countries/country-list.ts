import { Component, inject } from '@angular/core';
import { CountryDirectory } from '@erp/core';
import { AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge, injectListQuery, injectRecordRouting, type SelectOption } from '@erp/ui';
import { injectEmptyText } from '../data/empty-text';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { CountriesApi } from './countries-api';
import { countryModal } from './country-modal';
import type { Country } from './country-models';
import { CurrencyRates } from './currency-rates';

/** Countries: the list every country dropdown in the application reads, and the record modal over it (docs/adr/0028). */
@Component({
  selector: 'erp-country-list',
  imports: [AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './country-list.html',
})
export class CountryList {
  private readonly directory = inject(CountryDirectory);
  protected readonly rates = inject(CurrencyRates);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.country;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['name', 'code', 'currencyCode', 'isActive'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<Country>({
    api: inject(CountriesApi),
    query: this.query,
    noun: 'country',
    nameOf: (country) => country.name,
    changed: () => this.directory.reload(),
  });
  protected readonly records = injectRecordRouting(countryModal, {
    onSaved: () => {
      this.list.reload();
      this.directory.reload();
    },
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (country: Country): number => country.id;
  protected readonly tone = (country: Country) => (country.isDeleted ? ('removed' as const) : country.isActive ? null : ('muted' as const));
  protected readonly actionsOf = rowActionsFor(this.permissions);

  constructor() {
    this.rates.reload();
  }

  protected act(id: string, country: Country): void {
    switch (id) {
      case 'view':
        this.records.view(country.id);
        break;
      case 'edit':
        this.records.edit(country.id);
        break;
      default:
        void this.list.run(id as RowCommand, country);
    }
  }
}
