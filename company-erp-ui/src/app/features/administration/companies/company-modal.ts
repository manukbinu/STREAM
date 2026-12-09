import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { CompaniesApi } from './companies-api';
import type { CompanyDetail } from './company-models';
import { CompanyForm } from './company-form';

/** How a company opens: added, changed or looked at (docs/adr/0015). The list screen binds it to `?view=` and `?edit=`. */
export const companyModal = defineRecordModal<CompanyDetail, CompanyDetail>({
  component: CompanyForm,
  load: (id) => inject(CompaniesApi).get(id),
  header: (mode, company) => ({
    title: mode === 'create' ? 'Add company' : mode === 'edit' ? 'Edit company' : 'Company',
    recordLabel: company?.code,
    status: company === null ? undefined : company.isDeleted ? { label: 'Deleted', tone: 'neutral' } : company.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
