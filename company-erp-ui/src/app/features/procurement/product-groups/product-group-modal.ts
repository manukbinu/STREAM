import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ProductGroupForm } from './product-group-form';
import type { ProductGroup } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

/** How a product group opens: added, changed or looked at (docs/adr/0015). */
export const productGroupModal = defineRecordModal<ProductGroup, ProductGroup>({
  component: ProductGroupForm,
  load: (id) => inject(ProductGroupsApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add product group' : mode === 'edit' ? 'Edit product group' : 'Product group',
    recordLabel: record?.number,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
