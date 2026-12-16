// What a sorted list is, in one place: the data table shows it, `injectListQuery` keeps it in the address, and the API takes it as
// `sortBy` and `sortDirection`.

export type SortDirection = 'asc' | 'desc';

/** A list sorted by one column. `by` is the key the server sorts by (the column's `id`, unless the column says otherwise). */
export interface SortState {
  readonly by: string;
  readonly direction: SortDirection;
}

/**
 * How a list of records opens (docs/adr/0062): the record that was made last first. `createdAt` is the key every list's API takes for it. A list gives it as its
 * `defaultSort` and has `'createdAt'` among its `sortKeys`, so that a link with `?sort=createdAt:asc` shows the oldest first.
 */
export const NEWEST_FIRST: SortState = { by: 'createdAt', direction: 'desc' };

/** How the list of deleted records opens: the record that was deleted last first. Every list's API takes `deletedAt` for it, with `status=deleted`. */
export const LAST_DELETED_FIRST: SortState = { by: 'deletedAt', direction: 'desc' };

/** A key a person could never have typed into the address by accident: a name, as the API's whitelist spells them. */
const KEY = /^[A-Za-z][A-Za-z0-9_.-]{0,63}$/;

export function sameSort(a: SortState | null | undefined, b: SortState | null | undefined): boolean {
  return a === b || (!!a && !!b && a.by === b.by && a.direction === b.direction);
}

/** `name:asc` as the address writes it. */
export function formatSort(sort: SortState): string {
  return `${sort.by}:${sort.direction}`;
}

/**
 * Reads `name:asc` or `name:desc`. Anything else (no direction, a third word, a key the list does not sort by) is `null`, never an
 * error: an address is typed, pasted and edited by people, and a list that fell over on a bad one would be a worse list.
 */
export function parseSort(text: string | null | undefined, allowed?: readonly string[]): SortState | null {
  if (!text) {
    return null;
  }

  const [by, direction, ...rest] = text.split(':');
  const lower = direction?.toLowerCase();
  if (rest.length > 0 || (lower !== 'asc' && lower !== 'desc') || !KEY.test(by)) {
    return null;
  }
  if (allowed !== undefined && !allowed.includes(by)) {
    return null;
  }
  return { by, direction: lower };
}

/** What pressing the header of `key` asks for: that column ascending, or, if it is the sorted one, the other way round. */
export function nextSort(current: SortState | null | undefined, key: string): SortState {
  return current?.by === key ? { by: key, direction: current.direction === 'asc' ? 'desc' : 'asc' } : { by: key, direction: 'asc' };
}
