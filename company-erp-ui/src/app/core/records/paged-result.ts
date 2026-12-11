import { HttpParams } from '@angular/common/http';

/** One page of a list, as the API sends it (`PagedResult<T>`). */
export interface PagedResult<T> {
  readonly items: readonly T[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly totalPages: number;
  readonly hasPrevious: boolean;
  readonly hasNext: boolean;
}

/** What a list asks the API for: its page, sort, search and filters, as the list screen's query state produces them. */
export type ListParams = Readonly<Record<string, string | number | boolean | null | undefined>>;

/** Query parameters from a list's state: whatever is not set is left out, so the API's own defaults apply. */
export function toHttpParams(params: ListParams): HttpParams {
  let result = new HttpParams();
  for (const [name, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      result = result.set(name, String(value));
    }
  }
  return result;
}
