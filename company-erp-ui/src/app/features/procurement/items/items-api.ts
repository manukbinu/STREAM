import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX, type ManufacturerChoice } from '@erp/core';
import { map, type Observable } from 'rxjs';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { ProductGroupOption } from '../product-groups/product-group-models';
import type {
  CustomerChoice,
  ItemDetail,
  ItemInput,
  ItemSummary,
  ItemSupplierResolution,
  SupplierIdChoice,
  UnitChoice,
} from './item-models';

/** The items of the company the person is working in, and the choices their form offers. */
@Service()
export class ItemsApi extends ProcurementApi<ItemSummary, ItemDetail, ItemInput> {
  constructor() {
    super('items');
  }

  /** The ID to propose for a new item; null when there is none to follow yet. */
  nextCode(): Observable<string | null> {
    return this.http.get<{ readonly code: string | null }>(`${this.base}/next-code`).pipe(map((next) => next.code ?? null));
  }

  /**
   * Who an enquiry for the item goes to, by supplier ID only, and whether they were found through the item, its manufacturer, its sub group or its main group (or are the item's own
   * manufacturers, asked directly).
   */
  suppliersOf(id: number): Observable<ItemSupplierResolution> {
    return this.http.get<ItemSupplierResolution>(`${this.base}/${id}/suppliers`);
  }

  /** The main groups and the sub groups an item can be listed under (a sub group says which main group it belongs to). The third level is the items themselves. */
  productGroups(): Observable<readonly ProductGroupOption[]> {
    return this.http.get<readonly ProductGroupOption[]>(
      `${API_PREFIX}/procurement/product-groups/options`,
    );
  }

  units(): Observable<readonly UnitChoice[]> {
    return this.http.get<readonly UnitChoice[]>(`${API_PREFIX}/procurement/units-of-measure/options`);
  }

  /** The customers a part number can be given for. */
  customers(): Observable<readonly CustomerChoice[]> {
    return this.http.get<readonly CustomerChoice[]>(`${API_PREFIX}/operations/customers/options`);
  }

  /**
   * The suppliers an item can name, by ID and nothing else: an item never shows who a supplier is. The active suppliers whose ID contains `search`, fifty at the most (a company
   * has more than a thousand); with `ids`, those as well, whatever their status.
   */
  supplierIds(search = '', ids: readonly number[] = []): Observable<readonly SupplierIdChoice[]> {
    let params = new HttpParams();
    const text = search.trim();
    if (text !== '') {
      params = params.set('search', text);
    }
    if (ids.length > 0) {
      params = params.set('ids', ids.join(','));
    }
    return this.http.get<readonly SupplierIdChoice[]>(`${API_PREFIX}/operations/suppliers/id-options`, { params });
  }

  /** The manufacturers a supplier deals in: what it can be approved for on an item. A supplier the person may not see is not found. */
  manufacturersOfSupplier(supplierId: number): Observable<readonly ManufacturerChoice[]> {
    return this.http.get<readonly ManufacturerChoice[]>(`${this.base}/suppliers/${supplierId}/manufacturers`);
  }
}
