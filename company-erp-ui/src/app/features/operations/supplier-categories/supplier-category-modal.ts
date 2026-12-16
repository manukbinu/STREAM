import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { SupplierCategoryForm } from './supplier-category-form';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

/** How an supplier category opens: added, changed or looked at (docs/adr/0015). */
export const supplierCategoryModal = defineRecordModal<SupplierCategory, SupplierCategory>({
  component: SupplierCategoryForm,
  load: (id) => inject(SupplierCategoriesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add supplier category' : mode === 'edit' ? 'Edit supplier category' : 'supplier category',
    recordLabel: record?.name,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
