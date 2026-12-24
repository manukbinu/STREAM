import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ChargeTypeForm } from './charge-type-form';
import type { ChargeType } from './charge-type-models';
import { ChargeTypesApi } from './charge-types-api';

/** How a charge type opens: added, changed or looked at (docs/adr/0015). */
export const chargeTypeModal = defineRecordModal<ChargeType, ChargeType>({
  component: ChargeTypeForm,
  load: (id) => inject(ChargeTypesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add charge type' : mode === 'edit' ? 'Edit charge type' : 'Charge type',
    recordLabel: record?.name,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
