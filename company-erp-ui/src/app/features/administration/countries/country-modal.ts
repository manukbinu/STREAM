import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { CountriesApi } from './countries-api';
import { CountryForm } from './country-form';
import type { Country } from './country-models';

/** How a country opens: added, changed or looked at (docs/adr/0015). */
export const countryModal = defineRecordModal<Country, Country>({
  component: CountryForm,
  load: (id) => inject(CountriesApi).get(id),
  header: (mode, country) => ({
    title: mode === 'create' ? 'Add country' : mode === 'edit' ? 'Edit country' : 'Country',
    recordLabel: country?.code,
    status: country === null ? undefined : country.isDeleted ? { label: 'Deleted', tone: 'neutral' } : country.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
