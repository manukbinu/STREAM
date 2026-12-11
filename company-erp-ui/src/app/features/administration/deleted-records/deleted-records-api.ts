import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';
import { toHttpParams, type ListParams, type PagedResult } from '@erp/core/records';
import type { DeletedRow, DeletedType } from './deleted-types';

/**
 * The deleted records of every kind. There is no service of their own: each kind is asked of its own API for its deleted ones, and is brought
 * back by its own Restore, so every rule of that record (permission, scope, a code that has been taken since) applies here too.
 */
@Service()
export class DeletedRecordsApi {
  private readonly http = inject(HttpClient);

  list(type: DeletedType, params: ListParams): Observable<PagedResult<DeletedRow>> {
    const url = type.path === undefined ? this.url(type) : `${this.url(type)}/deleted`;
    return this.http.get<PagedResult<DeletedRow>>(url, { params: toHttpParams({ ...params, status: 'deleted' }) });
  }

  get(type: DeletedType, id: number): Observable<DeletedRow> {
    if (type.path !== undefined) {
      return this.http.get<DeletedRow>(`${this.url(type)}/deleted/${id}`);
    }
    // A deleted record is "not found" unless it is asked for. Users and roles always answer with it.
    return this.http.get<DeletedRow>(`${this.url(type)}/${id}`, { params: { includeDeleted: true } });
  }

  restore(type: DeletedType, id: number): Observable<unknown> {
    return this.http.post(`${this.url(type)}/${id}/restore`, null);
  }

  private url(type: DeletedType): string {
    return `${API_PREFIX}/${type.path ?? `${type.module ?? 'administration'}/${type.key}`}`;
  }
}
