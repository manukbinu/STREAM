import { type Signal, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { isDateOnly } from '../forms/date-picker/dates';
import { SEARCH_MAX_LENGTH } from './list-query';

/** What a keyset list's address uses for itself. A filter cannot have one of these names, and `view` and `edit` belong to the record modal. */
const RESERVED = ['pageSize', 'q', 'before', 'after', 'view', 'edit'];

/** The longest value a filter can have in the address, and the most values a list filter can hold. */
const FILTER_MAX_LENGTH = 100;
const LIST_MAX_VALUES = 20;

/** A cursor is made of printable characters with no space in it: the server decides what it means, and refuses what it does not understand. */
const CURSOR = /^[\x21-\x7E]{1,512}$/;

export const KEYSET_PAGE_SIZES: readonly number[] = [25, 50, 100, 200];
const DEFAULT_PAGE_SIZE = 50;

/**
 * What the list asks the API for: `limit`, `before` or `after` (the cursor), `search`, each filter that has a value, and each list filter that has
 * some. A list filter is an array, which the API takes repeated (`?activityType=Create&activityType=Update`).
 */
export type KeysetParams = Readonly<Record<string, string | number | readonly string[]>>;

/** One filter of a list, besides the search: a person, a company, a day. Its value is a short piece of text, as it is in the address. */
export interface KeysetQueryFilter {
  /** What the list shows while the address says nothing about this filter. Default: nothing (`''`): not filtered. */
  readonly default?: string;
  /** The values the address may carry; anything else is taken as the default. Without this, any text up to 100 characters is a value. */
  readonly values?: readonly string[];
  /** The value is an id: digits only. */
  readonly numeric?: boolean;
  /** The value is a calendar day, `yyyy-MM-dd`. */
  readonly date?: boolean;
  /** Filters of one group count as one when the list says how many things narrow it: the two ends of a range of days are one. */
  readonly group?: string;
}

/** A filter that holds several values at once, such as the kinds of activity to show. In the address it is repeated. */
export interface KeysetQueryList {
  /** The values the address may carry; anything else is left out. Without this, any text up to 100 characters is a value. */
  readonly values?: readonly string[];
  /** The most values it holds. Default: 20. */
  readonly max?: number;
}

export interface KeysetQueryConfig<F extends string = never, L extends string = never> {
  /** Rows per page while the address says nothing. Default: 50. */
  readonly pageSize?: number;
  /** The page sizes a person can choose. Default: 25, 50, 100 and 200. */
  readonly pageSizes?: readonly number[];
  /** The list's own filters, by the name they have in the address and in the API. */
  readonly filters?: Readonly<Record<F, KeysetQueryFilter>>;
  /** The list's filters that hold several values. */
  readonly lists?: Readonly<Record<L, KeysetQueryList>>;
}

/** Where the list is: the page after (older than) a cursor, or the page before (newer than) one. Nothing is the first page, the newest. */
export interface KeysetCursor {
  readonly direction: 'before' | 'after';
  readonly value: string;
}

const cleanSearch = (raw: string | null | undefined): string => (raw ?? '').trim().slice(0, SEARCH_MAX_LENGTH);

const sameStrings = (a: readonly string[], b: readonly string[]): boolean => a.length === b.length && a.every((value, index) => value === b[index]);

/**
 * The state of a list that has no page numbers and no total (a long log, read from the newest to the oldest in pages that each end in a cursor):
 * its filters and its place, kept in the address, so that the list can be linked to, the Back button works and a refresh keeps the place. It is
 * `ListQuery`'s sister, with the same ideas, made with {@link injectKeysetQuery}.
 *
 *  - **The address is the one source of truth.** The signals read it and the `set…` methods write it; a change shows in the signals when the
 *    navigation it causes is done, a moment later. Several calls in one go make one navigation.
 *  - **Defaults are left out of the address**, so `/activity-log` is the list at its start, and `?before=Zm9v&userId=7` says only what differs.
 *  - **Where the list is** is a cursor: `?before=<cursor>` is the page after the cursor (older), `?after=<cursor>` the page before it (newer), and
 *    neither is the newest page. Changing a filter, the search or the page size starts again from the newest.
 *  - **A bad address is never an error.** An unknown or malformed value is the default, a page size the list does not offer is the default, and an
 *    address with both a `before` and an `after` is the newest page.
 *  - **Other parameters are left alone**: `view` and `edit`, which open a record over the list, and any the list does not know.
 *  - **History.** Moving along, a filter and a page size are new entries (Back goes to where the list was); typing in the search replaces the entry.
 */
export class KeysetQuery<F extends string = never, L extends string = never> {
  private readonly router = inject(Router);
  // The route of the screen the list is on. A list that is not under a router outlet (a card of the UI kit, a unit test) has the root.
  private readonly route = inject(ActivatedRoute, { optional: true }) ?? this.router.routerState.root;
  private readonly query = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });

  private readonly defaultPageSize: number;
  private readonly filterConfigs: Readonly<Record<F, KeysetQueryFilter>>;
  private readonly filterKeys: readonly F[];
  private readonly listConfigs: Readonly<Record<L, KeysetQueryList>>;
  private readonly listKeys: readonly L[];

  /** The page sizes a person can choose, for the paginator. */
  readonly pageSizes: readonly number[];

  readonly pageSize: Signal<number>;
  /** The search text, without the spaces round it; `''` for none. */
  readonly search: Signal<string>;
  /** The value of each filter, by name: its text, or its default (`''` if it has none). */
  readonly filters: Readonly<Record<F, Signal<string>>>;
  /** The values of each filter that holds several, by name. */
  readonly lists: Readonly<Record<L, Signal<readonly string[]>>>;
  /** Where the list is, or `null` for the newest page. */
  readonly cursor: Signal<KeysetCursor | null>;
  /** What to ask the API for. Hand it to a resource: it changes exactly when the list has to be fetched again. */
  readonly params: Signal<KeysetParams>;
  /** How many things narrow the list: the search (one), each filter that is not at its default (a group of them is one) and each list that holds something. */
  readonly activeFilterCount: Signal<number>;

  private pending: Record<string, string | readonly string[] | null> | null = null;
  private pendingReplace = true;

  constructor(config: KeysetQueryConfig<F, L>) {
    this.filterConfigs = config.filters ?? ({} as Readonly<Record<F, KeysetQueryFilter>>);
    this.filterKeys = Object.keys(this.filterConfigs) as F[];
    this.listConfigs = config.lists ?? ({} as Readonly<Record<L, KeysetQueryList>>);
    this.listKeys = Object.keys(this.listConfigs) as L[];
    const names = [...this.filterKeys, ...this.listKeys];
    const clash = names.find((key) => RESERVED.includes(key));
    if (clash !== undefined) {
      throw new Error(`A list filter cannot be called "${clash}": the address uses it for something else (${RESERVED.join(', ')}).`);
    }
    const twice = names.find((key, index) => names.indexOf(key) !== index);
    if (twice !== undefined) {
      throw new Error(`Two filters of a list are called "${twice}".`);
    }

    this.defaultPageSize = config.pageSize ?? DEFAULT_PAGE_SIZE;
    const sizes = config.pageSizes ?? KEYSET_PAGE_SIZES;
    this.pageSizes = sizes.includes(this.defaultPageSize) ? sizes : [...sizes, this.defaultPageSize].sort((a, b) => a - b);

    this.pageSize = computed(() => {
      const size = Number(this.query().get('pageSize'));
      return this.pageSizes.includes(size) ? size : this.defaultPageSize;
    });
    this.search = computed(() => cleanSearch(this.query().get('q')));
    this.filters = Object.fromEntries(this.filterKeys.map((key) => [key, computed(() => this.filterValue(key, this.query().get(key)))] as const)) as Readonly<
      Record<F, Signal<string>>
    >;
    this.lists = Object.fromEntries(
      this.listKeys.map((key) => [key, computed(() => this.listValues(key, this.query().getAll(key)), { equal: sameStrings })] as const),
    ) as Readonly<Record<L, Signal<readonly string[]>>>;

    this.cursor = computed(
      () => {
        const before = this.query().get('before');
        const after = this.query().get('after');
        const usable = (value: string | null): value is string => value !== null && CURSOR.test(value);
        // Both is nonsense, and so is a cursor with something in it that no cursor has: the newest page is where a list starts again.
        if (before !== null && after !== null) {
          return null;
        }
        return usable(before) ? { direction: 'before', value: before } : usable(after) ? { direction: 'after', value: after } : null;
      },
      { equal: (a, b) => a?.direction === b?.direction && a?.value === b?.value },
    );

    this.params = computed(() => {
      const params: Record<string, string | number | readonly string[]> = { limit: this.pageSize() };
      const cursor = this.cursor();
      if (cursor !== null) {
        params[cursor.direction] = cursor.value;
      }
      const search = this.search();
      if (search !== '') {
        params['search'] = search;
      }
      for (const key of this.filterKeys) {
        const value = this.filters[key]();
        if (value !== '') {
          params[key] = value;
        }
      }
      for (const key of this.listKeys) {
        const values = this.lists[key]();
        if (values.length > 0) {
          params[key] = values;
        }
      }
      return params;
    });

    this.activeFilterCount = computed(() => {
      const active = new Set<string>();
      if (this.search() !== '') {
        active.add('q');
      }
      for (const key of this.filterKeys) {
        if (this.filters[key]() !== (this.filterConfigs[key].default ?? '')) {
          active.add(this.filterConfigs[key].group ?? key);
        }
      }
      for (const key of this.listKeys) {
        if (this.lists[key]().length > 0) {
          active.add(key);
        }
      }
      return active.size;
    });
  }

  /** Goes to the page after (older than) a cursor, which the page that is shown gave. */
  older(cursor: string): void {
    this.apply({ before: CURSOR.test(cursor) ? cursor : null, after: null }, false);
  }

  /** Goes to the page before (newer than) a cursor, which the page that is shown gave. */
  newer(cursor: string): void {
    this.apply({ after: CURSOR.test(cursor) ? cursor : null, before: null }, false);
  }

  /**
   * Goes to the newest page. `replace` takes the place of the entry in the history instead of adding one, for a list that is putting itself
   * right (the server did not understand the cursor) and not going anywhere.
   */
  newest(replace = false): void {
    this.apply({ before: null, after: null }, replace);
  }

  /** Shows this many rows per page, from the newest. A size the list does not offer is the default. */
  setPageSize(size: number): void {
    const value = this.pageSizes.includes(size) ? size : this.defaultPageSize;
    this.apply({ pageSize: value === this.defaultPageSize ? null : String(value), before: null, after: null }, false);
  }

  /** Searches, from the newest. This replaces the entry in the history: the person is typing, not going places. */
  setSearch(text: string): void {
    const search = cleanSearch(text);
    this.apply({ q: search === '' ? null : search, before: null, after: null }, true);
  }

  /** Sets a filter, from the newest. `null`, `''` and the default take it out of the address. */
  setFilter(key: F, value: string | null): void {
    const config = this.filterConfigs[key];
    const normal = this.filterValue(key, value);
    this.apply({ [key]: normal === (config.default ?? '') ? null : normal, before: null, after: null }, false);
  }

  /** Sets what a list filter holds, from the newest. Nothing takes it out of the address. */
  setList(key: L, values: readonly string[]): void {
    const normal = this.listValues(key, values);
    this.apply({ [key]: normal.length === 0 ? null : normal, before: null, after: null }, false);
  }

  /** Puts the search and every filter back, from the newest. The page size stays: it is not a filter. */
  clearFilters(): void {
    this.apply({ q: null, before: null, after: null, ...Object.fromEntries([...this.filterKeys, ...this.listKeys].map((key) => [key, null])) }, false);
  }

  private filterValue(key: F, raw: string | null | undefined): string {
    const config = this.filterConfigs[key];
    const fallback = config.default ?? '';
    const text = (raw ?? '').trim();
    if (text === '' || text.length > FILTER_MAX_LENGTH) {
      return fallback;
    }
    if (config.values !== undefined && !config.values.includes(text)) {
      return fallback;
    }
    if (config.numeric === true && !/^\d{1,18}$/.test(text)) {
      return fallback;
    }
    if (config.date === true && !isDateOnly(text)) {
      return fallback;
    }
    return text;
  }

  /** The values of a list filter that the address may carry, once each, in the order they were given. */
  private listValues(key: L, raw: readonly string[]): readonly string[] {
    const config = this.listConfigs[key];
    const kept = raw
      .map((value) => value.trim())
      .filter((value, index, all) => value !== '' && value.length <= FILTER_MAX_LENGTH && all.indexOf(value) === index)
      .filter((value) => config.values === undefined || config.values.includes(value));
    return kept.slice(0, Math.max(1, config.max ?? LIST_MAX_VALUES));
  }

  /** Asks for these changes to the address (`null` takes a parameter out), together with whatever is asked for in the same breath. */
  private apply(changes: Record<string, string | readonly string[] | null>, replaceUrl: boolean): void {
    const first = this.pending === null;
    this.pending = { ...this.pending, ...changes };
    // One entry of history is enough for a batch, and one that adds an entry wins over one that replaces it.
    this.pendingReplace = (first || this.pendingReplace) && replaceUrl;
    if (first) {
      queueMicrotask(() => this.flush());
    }
  }

  private flush(): void {
    const queryParams = this.pending;
    const replaceUrl = this.pendingReplace;
    this.pending = null;
    this.pendingReplace = true;
    if (queryParams === null) {
      return;
    }

    void this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge', replaceUrl, preserveFragment: true });
  }
}

/**
 * Makes the state of a list that has no pages (see {@link KeysetQuery}). Call it where `inject()` works: a field of the list's component.
 *
 * ```ts
 * protected readonly query = injectKeysetQuery({
 *   filters: { userId: { numeric: true }, from: { date: true, group: 'dates' }, to: { date: true, group: 'dates' } },
 *   lists: { activityType: {} },
 * });
 * protected readonly page = rxResource({ params: () => this.query.params(), stream: ({ params }) => this.api.list(params) });
 * ```
 *
 * ```html
 * <erp-keyset-paginator [hasNewer]="!!page.olderCursor" ... (older)="query.older(cursor)" (newer)="query.newer(cursor)" />
 * ```
 */
export function injectKeysetQuery<F extends string = never, L extends string = never>(config: KeysetQueryConfig<F, L> = {}): KeysetQuery<F, L> {
  return new KeysetQuery<F, L>(config);
}
