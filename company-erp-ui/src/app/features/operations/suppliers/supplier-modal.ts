import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { SupplierForm } from './supplier-form';
import type { SupplierDetail } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

/** How a supplier opens: added, changed or looked at (docs/adr/0015). */
export const supplierModal = defineRecordModal<SupplierDetail, SupplierDetail>({
  component: SupplierForm,
  load: (id) => inject(SuppliersApi).get(id),
  header: (mode, supplier) => ({
    title: mode === 'create' ? 'Add supplier' : mode === 'edit' ? 'Edit supplier' : 'Supplier',
    recordLabel: supplier?.code,
    status: supplier === null ? undefined : supplier.isDeleted ? { label: 'Deleted', tone: 'neutral' } : supplier.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  size: 'xl',
  saveAndNew: true,
});
