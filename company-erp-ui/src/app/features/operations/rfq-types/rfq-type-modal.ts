import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { RfqTypeForm } from './rfq-type-form';
import type { RfqType } from './rfq-type-models';
import { RfqTypesApi } from './rfq-types-api';

/** How an RFQ type opens: added, changed or looked at (docs/adr/0015). */
export const rfqTypeModal = defineRecordModal<RfqType, RfqType>({
  component: RfqTypeForm,
  load: (id) => inject(RfqTypesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add RFQ type' : mode === 'edit' ? 'Edit RFQ type' : 'RFQ type',
    recordLabel: record?.name,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
