import { Injector } from '@angular/core';
import type { MadeItem, NewItemRequest } from '@erp/core';
import { RecordModals, defineRecordModal } from '@erp/ui';
import { itemModal } from './item-modal';
import type { ItemDetail } from './item-models';
import { ITEM_START } from './item-start';

/**
 * Opens the window an item is added in over whatever is on screen, started with what is known of the item, and resolves to the item the person made, or to nothing
 * when they closed it without saving. It is the Procurement side of `ITEM_CREATOR` (docs/adr/0053): the application's root hands it to the screens that need an
 * item made without importing this feature.
 *
 * The window is the item's own, with every tab and every check of an item added from the list, so whatever the file did not say (the main group and sub group, the suppliers, the
 * rest) is for the person to fill in. It has no Save and New: whoever asked opens the next window, if there is one, when this one has closed.
 */
export async function createItem(parent: Injector, request: NewItemRequest): Promise<MadeItem | undefined> {
  const injector = Injector.create({ providers: [{ provide: ITEM_START, useValue: request }], parent });
  const definition = defineRecordModal<ItemDetail, ItemDetail>({
    ...itemModal,
    saveAndNew: false,
    header: () => ({ title: request.title, description: request.description }),
  });

  const saved = await parent.get(RecordModals).open(definition, { mode: 'create' }, { injector }).result;
  return saved === undefined ? undefined : { id: saved.id, code: saved.code, name: saved.name };
}
