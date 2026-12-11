import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { TermsApi } from './terms-api';
import { TermsForm } from './terms-form';
import type { Terms } from './terms-models';

/** How a set of terms opens: added, changed or looked at (docs/adr/0015). */
export const termsModal = defineRecordModal<Terms, Terms>({
  component: TermsForm,
  load: (id) => inject(TermsApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add terms and conditions' : mode === 'edit' ? 'Edit terms and conditions' : 'Terms and conditions',
    recordLabel: record?.title,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
