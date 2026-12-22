import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { QuotationForm } from './quotation-form';
import type { QuotationDetail } from './quotation-models';
import { QuotationsApi } from './quotations-api';

/** How a supplier's quotation opens: added, changed or looked at (docs/adr/0015). It has items, mails and files, so it takes the whole window. */
export const quotationModal = defineRecordModal<QuotationDetail, QuotationDetail>({
  component: QuotationForm,
  // A deleted quotation is read too, so that View works on a row of the Deleted filter.
  load: (id) => inject(QuotationsApi).get(id),
  header: (mode, quotation) => ({
    title: mode === 'create' ? 'New supplier quotation' : mode === 'edit' && quotation?.isDeleted === false ? 'Edit supplier quotation' : 'Supplier quotation',
    recordLabel: quotation?.number,
    status: quotation?.isDeleted ? { label: 'Deleted', tone: 'neutral' } : undefined,
  }),
  size: 'fullscreen',
});
