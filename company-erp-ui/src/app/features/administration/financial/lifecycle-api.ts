import { RecordsApi } from '../data/records-api';
import type { Observable } from 'rxjs';
import type { LifecycleActionId } from './lifecycle';

/**
 * What a record that has a life cycle (a financial year or period) is asked to do: open, close, lock, and reopen with a reason
 * (`POST /api/v1/administration/<resource>/{id}/open|close|lock|reopen`). The server answers with the record as it is now, or with nothing at all;
 * a screen that needs the record asks for it again.
 */
export abstract class LifecycleApi<TSummary, TDetail, TCreate, TUpdate = TCreate> extends RecordsApi<TSummary, TDetail, TCreate, TUpdate> {
  open(id: number): Observable<TDetail | null> {
    return this.http.post<TDetail | null>(`${this.base}/${id}/open`, null);
  }

  close(id: number): Observable<TDetail | null> {
    return this.http.post<TDetail | null>(`${this.base}/${id}/close`, null);
  }

  lock(id: number): Observable<TDetail | null> {
    return this.http.post<TDetail | null>(`${this.base}/${id}/lock`, null);
  }

  /** The reason is what the person said when asked: the server refuses a reopening without one (`financial.reason_required`). */
  reopen(id: number, reason: string): Observable<TDetail | null> {
    return this.http.post<TDetail | null>(`${this.base}/${id}/reopen`, { reason });
  }

  /** Whichever of the four `action` names. */
  run(action: LifecycleActionId, id: number, reason?: string): Observable<TDetail | null> {
    switch (action) {
      case 'open':
        return this.open(id);
      case 'close':
        return this.close(id);
      case 'lock':
        return this.lock(id);
      case 'reopen':
        return this.reopen(id, reason ?? '');
    }
  }
}
