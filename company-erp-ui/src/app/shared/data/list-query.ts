import { type Signal, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { formatSort, parseSort, sameSort, type SortState } from './sort';

/** The longest search text the address carries (and the search box takes). */
export const SEARCH_MAX_LENGTH = 200;
/** The longest value a filter can have in the address. */
const FILTER_MAX_LENGTH = 100;

/** The page sizes of a list unless it says otherwise. */
export const DEFAULT_PAGE_SIZES: readonly number[] = [10, 25, 50, 100];
const DEFAULT_PAGE_SIZE = 25;

/** What a list's address uses for itself. A filter cannot have one of these names, and `view` and `edit` belong to the record modal. */
const RESERVED = ['page', 'pageSize', 'sort', 'q', 'view', 'edit'];

/** What the list asks the API for: `page`, `pageSize`, `sortBy`, `sortDirection`, `search` and each filter that has a value. */
export type ListParams = Readonly<Record<string, string | number>>;

/** One filter of a list, besides the search: a status, a role. Its value is a short piece of text, as it is in the address. */
export interface ListQueryFilter {
  /** What the list shows while the address says nothing about this filter. Default: nothing (`''`): not filtered. */
  readonly default?: string;
  /** The values the address may carry; anything else is taken as the default. Without this, any text up to 100 characters is a value. */
  readonly values?: readonly string[];
  /** The value is an id: digits only. */
  readonly numeric?: boolean;
}

export interface ListQueryConfig<F extends string = never> {
  /**
   * How the list is sorted while the address says nothing. Without it, a list is not sorted until a person asks. A list of records says `NEWEST_FIRST`: the record made last
   * first (docs/adr/0062).
   */
  readonly defaultSort?: SortState;
  /** The keys the list can be sorted by (the columns that are `sortable`, and `'createdAt'` for a list that opens newest first). Without it, any key that is a plain name. */
  readonly sortKeys?: readonly string[];
  /** Rows per page while the address says nothing. Default: 25. */
  readonly pageSize?: number;
  /** The page sizes a person can choose. Default: 10, 25, 50 and 100. */
  readonly pageSizes?: readonly number[];
  /** The list's own filters, by the name they have in the address and in the API: `{ status: { default: 'all', values: ['all', 'active'] } }`. */
  readonly filters?: Readonly<Record<F, ListQueryFilter>>;
}

const cleanSearch = (raw: string | null | undefined): string => (raw ?? '').trim().slice(0, SEARCH_MAX_LENGTH);

/** A page number is a whole number of one or more; whatever else is written there is the first page. */
const parsePage = (raw: string | null): number => (raw !== null && /^[1-9]\d{0,8}$/.test(raw) ? Number(raw) : 1);

/**
 * The state of a list (page, page size, sort, search and filters), kept in the address so that a list can be linked to, the Back button
 * works and a refresh keeps the place. Make it in the list's component with {@link injectListQuery}.
 *
 *  - **The address is the one source of truth.** The signals read it and the `set…` methods write it; a change shows in the signals when
 *    the navigation it causes is done, a moment later. Several calls in one go (a filter and the page) make one navigation.
 *  - **Defaults are left out of the address**, so `/companies` is the list at its start, and `?q=acme&page=2` says only what differs.
 *  - **Changing a filter, the search, the sort or the page size starts again at page 1.** (The search is not debounced here: the filter bar
 *    does that.)
 *  - **A bad address is never an error.** An unknown or malformed value is the default: `?page=-3`, `?sort=oops`, `?pageSize=7`,
 *    `?status=banana` all give the list at its start for that part.
 *  - **Other parameters are left alone**: `view` and `edit`, which open a record over the list, and any the list does not know.
 *  - **History.** Page, page size, sort and filters are new entries (Back goes to the previous page of the list); typing in the search
 *    replaces the entry, so Back does not step through every letter.
 */
export class ListQuery<F extends string = never> {
  private readonly router = inject(Router);
  // The route of the screen the list is on. A list that is not under a router outlet (a card of the UI kit, a unit test) has the root.
  private readonly route = inject(ActivatedRoute, { optional: true }) ?? this.router.routerState.root;
  private readonly query = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });

  private readonly defaultSort: SortState | null;
  private readonly sortKeys: readonly string[] | undefined;
  private readonly defaultPageSize: number;
  private readonly filterConfigs: Readonly<Record<F, ListQueryFilter>>;
  private readonly filterKeys: readonly F[];

  /** The page sizes a person can choose, for the paginator. */
  readonly pageSizes: readonly number[];

  /** The page, from 1. */
  readonly page: Signal<number>;
  readonly pageSize: Signal<number>;
  /** How the list is sorted: what the address says, or the default, or none. */
  readonly sort: Signal<SortState | null>;
  /** The search text, without the spaces round it; `''` for none. */
  readonly search: Signal<string>;
  /** The value of each filter, by name: its text, or its default (`''` if it has none). */
  readonly filters: Readonly<Record<F, Signal<string>>>;
  /** What to ask the API for. Hand it to `httpResource`: it changes exactly when the list has to be fetched again. */
  readonly params: Signal<ListParams>;
  /** How many things narrow the list: the search (one) and each filter that is not at its default. */
  readonly activeFilterCount: Signal<number>;

  private pending: Record<string, string | null> | null = null;
  private pendingReplace = true;

  constructor(config: ListQueryConfig<F>) {
    this.filterConfigs = config.filters ?? ({} as Readonly<Record<F, ListQueryFilter>>);
    this.filterKeys = Object.keys(this.filterConfigs) as F[];
    const clash = this.filterKeys.find((key) => RESERVED.includes(key));
    if (clash !== undefined) {
      throw new Error(`A list filter cannot be called "${clash}": the address uses it for something else (${RESERVED.join(', ')}).`);
    }

    this.defaultSort = config.defaultSort ?? null;
    this.sortKeys = config.sortKeys;
    this.defaultPageSize = config.pageSize ?? DEFAULT_PAGE_SIZE;
    const sizes = config.pageSizes ?? DEFAULT_PAGE_SIZES;
    this.pageSizes = sizes.includes(this.defaultPageSize) ? sizes : [...sizes, this.defaultPageSize].sort((a, b) => a - b);

    this.page = computed(() => parsePage(this.query().get('page')));
    this.pageSize = computed(() => {
      const size = Number(this.query().get('pageSize'));
      return this.pageSizes.includes(size) ? size : this.defaultPageSize;
    });
    this.sort = computed(() => parseSort(this.query().get('sort'), this.sortKeys) ?? this.defaultSort, { equal: sameSort });
    this.search = computed(() => cleanSearch(this.query().get('q')));
    this.filters = Object.fromEntries(
      this.filterKeys.map((key) => [key, computed(() => this.filterValue(key, this.query().get(key)))] as const),
    ) as Readonly<Record<F, Signal<string>>>;

    this.params = computed(() => {
      const params: Record<string, string | number> = { page: this.page(), pageSize: this.pageSize() };
      const sort = this.sort();
      if (sort !== null) {
        params['sortBy'] = sort.by;
        params['sortDirection'] = sort.direction;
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
      return params;
    });

    this.activeFilterCount = computed(
      () => (this.search() === '' ? 0 : 1) + this.filterKeys.filter((key) => this.filters[key]() !== (this.filterConfigs[key].default ?? '')).length,
    );
  }

  /** Goes to a page (from 1). Anything that is not a whole number of one or more is the first page. */
  setPage(page: number): void {
    this.apply({ page: this.pageValue(page) }, false);
  }

  /** Shows this many rows per page, from the first page. A size the list does not offer is the default. */
  setPageSize(size: number): void {
    const value = this.pageSizes.includes(size) ? size : this.defaultPageSize;
    this.apply({ pageSize: value === this.defaultPageSize ? null : String(value), page: null }, false);
  }

  /** Sorts the list, from the first page. `null` goes back to the default sort. */
  setSort(sort: SortState | null): void {
    const valid = sort !== null && parseSort(formatSort(sort), this.sortKeys) !== null ? sort : null;
    this.apply({ sort: valid === null || sameSort(valid, this.defaultSort) ? null : formatSort(valid), page: null }, false);
  }

  /** Searches, from the first page. This replaces the entry in the history: the person is typing, not going places. */
  setSearch(text: string): void {
    const search = cleanSearch(text);
    this.apply({ q: search === '' ? null : search, page: null }, true);
  }

  /** Sets a filter, from the first page. `null`, `''` and the default take it out of the address. */
  setFilter(key: F, value: string | null): void {
    const config = this.filterConfigs[key];
    const normal = this.filterValue(key, value);
    this.apply({ [key]: normal === (config.default ?? '') ? null : normal, page: null }, false);
  }

  /** Puts the search and every filter back, from the first page. The sort and the page size stay: they are not filters. */
  clearFilters(): void {
    this.apply({ q: null, page: null, ...Object.fromEntries(this.filterKeys.map((key) => [key, null])) }, false);
  }

  /**
   * For when the server says there are fewer pages than the address asked for (the last row of the last page was deleted, or the list
   * was linked to when it was longer): goes to the last page there is, without a new entry in the history.
   */
  clampPage(pageCount: number): void {
    if (!Number.isFinite(pageCount)) {
      return;
    }

    const last = Math.max(1, Math.floor(pageCount));
    if (this.page() > last) {
      this.apply({ page: last === 1 ? null : String(last) }, true);
    }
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
    return text;
  }

  private pageValue(page: number): string | null {
    const whole = Number.isInteger(page) && page >= 1 && page <= 999_999_999 ? page : 1;
    return whole === 1 ? null : String(whole);
  }

  /** Asks for these changes to the address (`null` takes a parameter out), together with whatever is asked for in the same breath. */
  private apply(changes: Record<string, string | null>, replaceUrl: boolean): void {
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
 * Makes the state of a list that lives in the address (see {@link ListQuery}). Call it where `inject()` works: a field of the list's
 * component.
 *
 * ```ts
 * protected readonly query = injectListQuery({
 *   defaultSort: NEWEST_FIRST,
 *   sortKeys: ['code', 'name', 'isActive', 'createdAt'],
 *   filters: { status: { default: 'all', values: ['all', 'active', 'inactive', 'deleted'] } },
 * });
 * protected readonly companies = httpResource<Paged<Company>>(() => ({ url: '/api/v1/administration/companies', params: this.query.params() }));
 * ```
 *
 * ```html
 * <erp-data-table [sort]="query.sort()" (sortChange)="query.setSort($event)" ... />
 * <erp-paginator [page]="query.page()" [pageSize]="query.pageSize()" [pageSizes]="query.pageSizes" [total]="total()"
 *                (pageChange)="query.setPage($event)" (pageSizeChange)="query.setPageSize($event)" />
 * ```
 */
export function injectListQuery<F extends string = never>(config: ListQueryConfig<F> = {}): ListQuery<F> {
  return new ListQuery<F>(config);
}
