import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { SupplierCategory, SupplierCategoryInput } from './supplier-category-models';

/** The supplier categories of the company the person is working in. */
@Service()
export class SupplierCategoriesApi extends RecordsApi<SupplierCategory, SupplierCategory, SupplierCategoryInput> {
  constructor() {
    super('supplier-categories', 'operations');
  }
}
