import { Service } from '@angular/core';
import type { Observable } from 'rxjs';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { ParentLevel, ProductGroup, ProductGroupImportResult, ProductGroupInput, ProductGroupOption } from './product-group-models';

/** The product groups of the company the person is working in, and the calls of their import. */
@Service()
export class ProductGroupsApi extends ProcurementApi<ProductGroup, ProductGroup, ProductGroupInput> {
  constructor() {
    super('product-groups');
  }

  /** The active groups of one level, by number: the main groups a sub group can sit under, or the sub groups a product group can. */
  options(level: ParentLevel): Observable<readonly ProductGroupOption[]> {
    return this.http.get<readonly ProductGroupOption[]>(`${this.base}/options`, { params: { level } });
  }

  /** Reads an Excel list and says what importing it would do. Nothing is saved. */
  checkImport(file: File): Observable<ProductGroupImportResult> {
    return this.send(file, false);
  }

  /** Reads an Excel list and saves it: groups it has and the company lacks are added, and the ones it says otherwise about are changed. Nothing is deleted. */
  import(file: File): Observable<ProductGroupImportResult> {
    return this.send(file, true);
  }

  private send(file: File, commit: boolean): Observable<ProductGroupImportResult> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ProductGroupImportResult>(`${this.base}/import`, form, { params: { commit } });
  }
}
