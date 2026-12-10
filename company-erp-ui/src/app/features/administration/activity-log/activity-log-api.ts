import { HttpClient, HttpParams } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { dayEnd, dayStart, type KeysetParams } from '@erp/ui';
import type { Observable } from 'rxjs';
import type { ActivityDetail, ActivityMeta, ActivityPage, ActivitySource, RecordHistoryItem } from './activity-models';

/** Where the list is, for what a person did: how many, and the cursor of the page to go to. */
export interface UserActivityParams {
  readonly limit?: number;
  readonly before?: string;
  readonly after?: string;
}

/** The query of a call: what has a value is asked for, a list is repeated, and nothing (or a blank) is left out. */
export type ActivityQuery = Readonly<Record<string, string | number | readonly string[] | undefined>>;

/**
 * The calls of the activity log (`/api/v1/administration/activity-logs`, Stage 7). Reading is all there is: no entry is ever added, changed or
 * removed from a screen. A list is read a page at a time with a cursor and no total (`before` for older entries, `after` for newer).
 */
@Service()
export class ActivityLogApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_PREFIX}/administration/activity-logs`;

  /**
   * One page of the log, newest first. `params` is what the list's query asks for (`limit`, `before` or `after`, `search`, the filters, `activityType` as
   * a list); a filter that is blank is left out. The days of `from` and `to` are the person's own days: they are asked for as the moments their days begin
   * and end, so that "today" is the person's today and not the one in UTC.
   */
  list(params: KeysetParams): Observable<ActivityPage> {
    return this.http.get<ActivityPage>(this.base, { params: toHttpParams(params) });
  }

  /** One entry in full. An entry the person may not see is a 404, exactly as one that does not exist. */
  get(id: number): Observable<ActivityDetail> {
    return this.http.get<ActivityDetail>(`${this.base}/${id}`);
  }

  /**
   * What was done to one record, oldest first: a plain list of at most 500 entries, each with the names of the properties it changed. A person who may
   * see none of it is told there is no such history (404), as for a record that does not exist.
   */
  recordHistory(entity: string, recordId: string): Observable<readonly RecordHistoryItem[]> {
    return this.http.get<readonly RecordHistoryItem[]>(`${this.base}/records/${encodeURIComponent(entity)}/${encodeURIComponent(recordId)}`);
  }

  /** What a person did, newest first, a page at a time like the list. */
  userActivity(userId: number, params: UserActivityParams = {}): Observable<ActivityPage> {
    return this.http.get<ActivityPage>(`${this.base}/users/${userId}`, { params: toHttpParams({ limit: params.limit, before: params.before, after: params.after }) });
  }

  /** What the filters offer. */
  meta(): Observable<ActivityMeta> {
    return this.http.get<ActivityMeta>(`${this.base}/meta`);
  }

  /** How far behind each service that has reported is in delivering its entries: a plain list, one row for each service. */
  sources(): Observable<readonly ActivitySource[]> {
    return this.http.get<readonly ActivitySource[]>(`${this.base}/sources`);
  }
}

/** The query string of a call: what has a value, a list repeated, and the person's own days as the moments they begin and end. */
export function toHttpParams(params: ActivityQuery): HttpParams {
  let result = new HttpParams();
  for (const [name, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === '') {
      continue;
    }

    if (typeof value === 'object') {
      for (const each of value) {
        if (each !== '') {
          result = result.append(name, each);
        }
      }
    } else if (name === 'from' || name === 'to') {
      const moment = (name === 'from' ? dayStart : dayEnd)(String(value));
      // Something that is not a day is not asked for: the server would only refuse it. A moment is asked for with both ends included, and the log keeps
      // microseconds: the last moment of a day is said to the microsecond, so that an entry in the last millisecond of the day is in it.
      result = moment === null ? result : result.set(name, name === 'to' ? moment.toISOString().replace(/Z$/, '999Z') : moment.toISOString());
    } else {
      result = result.set(name, String(value));
    }
  }
  return result;
}
