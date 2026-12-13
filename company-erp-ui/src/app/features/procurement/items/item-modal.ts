import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ItemForm } from './item-form';
import type { ItemDetail } from './item-models';
import { ItemsApi } from './items-api';

/** How an item opens: added, changed or looked at (docs/adr/0015). It has tabs, so it asks for the extra large window. */
export const itemModal = defineRecordModal<ItemDetail, ItemDetail>({
  component: ItemForm,
  load: (id) => inject(ItemsApi).get(id),
  header: (mode, item) => ({
    title: mode === 'create' ? 'Add item' : mode === 'edit' ? 'Edit item' : 'Item',
    recordLabel: item?.code,
    status: item === null ? undefined : item.isDeleted ? { label: 'Deleted', tone: 'neutral' } : item.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  size: 'xl',
  saveAndNew: true,
});
