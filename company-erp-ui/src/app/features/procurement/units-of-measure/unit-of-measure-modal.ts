import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { UnitOfMeasureForm } from './unit-of-measure-form';
import type { UnitOfMeasure } from './unit-of-measure-models';
import { UnitsOfMeasureApi } from './units-of-measure-api';

/** How a unit of measure opens: added, changed or looked at (docs/adr/0015). */
export const unitOfMeasureModal = defineRecordModal<UnitOfMeasure, UnitOfMeasure>({
  component: UnitOfMeasureForm,
  load: (id) => inject(UnitsOfMeasureApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add unit of measure' : mode === 'edit' ? 'Edit unit of measure' : 'Unit of measure',
    recordLabel: record?.code,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
