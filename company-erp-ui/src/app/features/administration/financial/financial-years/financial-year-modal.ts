import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { lifecycleBadge } from '../lifecycle';
import { FinancialYearForm } from './financial-year-form';
import type { FinancialYearDetail } from './financial-year-models';
import { FinancialYearsApi } from './financial-years-api';

/**
 * How a financial year opens: added, changed or looked at (docs/adr/0015). The size is the modal's own: a new year is a small form, and one that exists
 * has two tabs, which ask for the widest. Where it stands is said in the header, in words, as the lists say it.
 */
export const financialYearModal = defineRecordModal<FinancialYearDetail, FinancialYearDetail>({
  component: FinancialYearForm,
  load: (id) => inject(FinancialYearsApi).get(id),
  header: (mode, year) => ({
    title: mode === 'create' ? 'Add financial year' : mode === 'edit' ? 'Edit financial year' : (year?.name ?? 'Financial year'),
    recordLabel: year?.code,
    status:
      year === null
        ? undefined
        : year.isDeleted
          ? { label: 'Deleted', tone: 'neutral' }
          : { label: year.isActive ? lifecycleBadge(year.status).label : `${lifecycleBadge(year.status).label}, inactive`, tone: lifecycleBadge(year.status).tone },
  }),
  saveAndNew: true,
});
