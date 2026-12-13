import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ItemCategoriesApi } from './item-categories-api';
import { ItemCategoryForm } from './item-category-form';
import type { ItemCategory } from './item-category-models';

/** How an item category opens: added, changed or looked at (docs/adr/0015). */
export const itemCategoryModal = defineRecordModal<ItemCategory, ItemCategory>({
  component: ItemCategoryForm,
  load: (id) => inject(ItemCategoriesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add item category' : mode === 'edit' ? 'Edit item category' : 'Item category',
    recordLabel: record?.name,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
