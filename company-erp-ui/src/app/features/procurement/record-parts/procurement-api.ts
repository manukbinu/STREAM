import { RecordsApi } from '@erp/core/records';
import type { Observable } from 'rxjs';

/**
 * What the calls of the Procurement lists (items, item groups and units of measure) have in common: the paths are `/api/v1/procurement/<resource>`, and a record that has been
 * deleted can be read too, so that View works on the rows of the list's Deleted filter (the server answers "not found" for a deleted record
 * unless it is asked for one). Only Restore is offered on such a row, and the server refuses a change to it.
 */
export abstract class ProcurementApi<TSummary, TDetail, TCreate> extends RecordsApi<TSummary, TDetail, TCreate> {
  protected constructor(resource: string) {
    super(resource, 'procurement');
  }

  override get(id: number): Observable<TDetail> {
    return this.http.get<TDetail>(`${this.base}/${id}`, { params: { includeDeleted: true } });
  }
}
