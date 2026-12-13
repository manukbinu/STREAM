import { HttpClient } from '@angular/common/http';
import { inject } from '@angular/core';
import { API_PREFIX } from '../http/api-paths';
import type { Observable } from 'rxjs';
import { toHttpParams, type ListParams, type PagedResult } from './paged-result';

/**
 * The calls every record has: a list, one record, create, change, switch on and off, delete and bring back (docs/plan, Stage 5). Each
 * screen's API extends it with its own types and calls. The paths are `/api/v1/<module>/<resource>`.
 */
export abstract class RecordsApi<TSummary, TDetail, TCreate, TUpdate = TCreate> {
  protected readonly http = inject(HttpClient);
  protected readonly base: string;

  protected constructor(resource: string, module = 'administration') {
    this.base = `${API_PREFIX}/${module}/${resource}`;
  }

  /** The address of the list: what a print or an export of it is asked of (`/print`, `/export`), and a record is read under (`/{id}`). */
  address(): string {
    return this.base;
  }

  list(params: ListParams): Observable<PagedResult<TSummary>> {
    return this.http.get<PagedResult<TSummary>>(this.base, { params: toHttpParams(params) });
  }

  get(id: number): Observable<TDetail> {
    return this.http.get<TDetail>(`${this.base}/${id}`);
  }

  create(input: TCreate): Observable<TDetail> {
    return this.http.post<TDetail>(this.base, input);
  }

  /** `input` carries the `version` the record was loaded with. */
  update(id: number, input: TUpdate & { readonly version: number }): Observable<TDetail> {
    return this.http.put<TDetail>(`${this.base}/${id}`, input);
  }

  activate(id: number): Observable<TDetail> {
    return this.http.post<TDetail>(`${this.base}/${id}/activate`, null);
  }

  deactivate(id: number): Observable<TDetail> {
    return this.http.post<TDetail>(`${this.base}/${id}/deactivate`, null);
  }

  /** Soft delete: the record can be brought back. */
  remove(id: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  restore(id: number): Observable<TDetail> {
    return this.http.post<TDetail>(`${this.base}/${id}/restore`, null);
  }
}
