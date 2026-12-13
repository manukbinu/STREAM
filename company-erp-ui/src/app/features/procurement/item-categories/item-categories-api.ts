import { Service } from '@angular/core';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { ItemCategory, ItemCategoryInput } from './item-category-models';

/** The item categories of the company the person is working in. */
@Service()
export class ItemCategoriesApi extends ProcurementApi<ItemCategory, ItemCategory, ItemCategoryInput> {
  constructor() {
    super('item-categories');
  }
}
