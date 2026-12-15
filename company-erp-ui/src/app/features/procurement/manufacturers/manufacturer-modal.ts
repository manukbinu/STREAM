import { inject } from '@angular/core';
import { manufacturerLabel } from '@erp/core';
import { defineRecordModal } from '@erp/ui';
import { ManufacturerForm } from './manufacturer-form';
import type { Manufacturer } from './manufacturer-models';
import { ManufacturersApi } from './manufacturers-api';

/** How a manufacturer opens: added, changed or looked at (docs/adr/0015). */
export const manufacturerModal = defineRecordModal<Manufacturer, Manufacturer>({
  component: ManufacturerForm,
  load: (id) => inject(ManufacturersApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add manufacturer' : mode === 'edit' ? 'Edit manufacturer' : 'Manufacturer',
    recordLabel: record === null ? undefined : manufacturerLabel(record),
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
