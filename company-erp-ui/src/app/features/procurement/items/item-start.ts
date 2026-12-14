import { InjectionToken } from '@angular/core';
import type { NewItemRequest } from '@erp/core';

/**
 * What an item's window starts with when another screen opened it (`createItem`): what a customer's file said of the item. An item added from the Items list
 * has none, and the form starts empty with the next free ID. The window reads it once, as it is created, and never again.
 */
export const ITEM_START = new InjectionToken<NewItemRequest>('ITEM_START');
