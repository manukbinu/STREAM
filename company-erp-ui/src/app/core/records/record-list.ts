import { DestroyRef, Signal, computed, effect, inject, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ApiError } from '../http/api-error';
import { ConfirmService, NotificationService } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import type { PagedResult } from './paged-result';

/** What a list screen does to one record from its row: switch it on or off, delete it, bring it back. */
export type RowCommand = 'activate' | 'deactivate' | 'delete' | 'restore';

/** The calls a list needs of its API (`RecordsApi` has them all). */
export interface RecordListApi<TSummary> {
  list(params: Readonly<Record<string, string | number>>): Observable<PagedResult<TSummary>>;
  activate(id: number): Observable<unknown>;
  deactivate(id: number): Observable<unknown>;
  remove(id: number): Observable<unknown>;
  restore(id: number): Observable<unknown>;
}

/** What the list needs of its address-bound state (`injectListQuery` gives it). */
export interface RecordListQuery {
  readonly params: Signal<Readonly<Record<string, string | number>>>;
  clampPage(pageCount: number): void;
}

export interface RecordListOptions<TSummary extends { readonly id: number }> {
  readonly api: RecordListApi<TSummary>;
  readonly query: RecordListQuery;
  /** One record in a sentence: "company". */
  readonly noun: string;
  /** What the person calls this row: "Northwind Traders". */
  readonly nameOf: (row: TSummary) => string;
  /**
   * What else the list depends on, such as the company the person works in: when it changes the rows are fetched again, and the ones of the
   * old value are not shown meanwhile. Return `null` for "nothing to list yet", and nothing is fetched.
   */
  readonly scope?: () => string | null;
  /** Called after a command was done (the person switched something off, deleted it, ...): what else has to hear of it. */
  readonly changed?: () => void;
}

/** The sentence a command asks first, if it asks: switching off and deleting are the ones that change what people can do. */
function question(command: RowCommand, noun: string, name: string): { title: string; message: string; confirmLabel: string; tone: 'default' | 'danger' } | null {
  switch (command) {
    case 'deactivate':
      return { title: `Deactivate ${noun}?`, message: `${name} cannot be worked in until it is switched on again. Nothing is lost.`, confirmLabel: 'Deactivate', tone: 'default' };
    case 'delete':
      return { title: `Delete ${noun}?`, message: `${name} disappears from the lists. You can bring it back later with Restore.`, confirmLabel: 'Delete', tone: 'danger' };
    default:
      return null;
  }
}

const DONE: Readonly<Record<RowCommand, string>> = { activate: 'switched on', deactivate: 'switched off', delete: 'deleted', restore: 'restored' };

/**
 * The rows of a record list, loaded for the list's address and for what it depends on, and what a row can be told to do. A list screen
 * makes one of these (a field initialiser, like `inject()`) and draws it; it never touches HTTP.
 *
 *  - **Rows stay while they reload**, dimmed by the table, so the page does not flash empty on every page, sort or search; but rows of
 *    another company are never shown under this one.
 *  - **A page that is no longer there** (the last row of the last page was deleted, or the list was linked to when it was longer) moves to the
 *    last one that is.
 *  - **A command asks first when it changes what people can do** (switching off, deleting), does it, says so in a toast, and loads the list
 *    again; a refusal is the server's own words in a toast, and nothing changes.
 */
export class RecordList<TSummary extends { readonly id: number }> {
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly options: RecordListOptions<TSummary>;

  private readonly resource;
  private readonly loaded = signal<{ readonly scope: string | null; readonly page: PagedResult<TSummary> } | null>(null);
  private readonly busyState = signal<number | null>(null);

  /** The current page of rows, or null before the first one arrives (and while the scope has no rows to show). */
  readonly page: Signal<PagedResult<TSummary> | null>;
  readonly rows: Signal<readonly TSummary[]>;
  readonly total: Signal<number>;
  /** A page is being fetched (the first, or a new one). */
  readonly loading: Signal<boolean>;
  /** Why the list could not be loaded, if it could not. */
  readonly error: Signal<ApiError | null>;
  /** The record a command is working on, so its row can be switched off meanwhile. */
  readonly busy = this.busyState.asReadonly();

  constructor(options: RecordListOptions<TSummary>) {
    this.options = options;
    const scope = options.scope ?? (() => '');

    this.resource = rxResource({
      params: () => {
        const current = scope();
        return current === null ? undefined : { query: options.query.params(), scope: current };
      },
      stream: ({ params }) => options.api.list(params.query),
    });

    effect(() => {
      if (this.resource.hasValue()) {
        const value = this.resource.value();
        untracked(() => this.loaded.set({ scope: scope(), page: value }));
      }
    });

    this.page = computed(() => {
      const loaded = this.loaded();
      return loaded !== null && loaded.scope === scope() ? loaded.page : null;
    });
    this.rows = computed(() => this.page()?.items ?? []);
    this.total = computed(() => this.page()?.totalCount ?? 0);
    this.loading = computed(() => this.resource.isLoading());
    this.error = computed(() => {
      const error = this.resource.error();
      return error === undefined ? null : ApiError.from(error);
    });

    effect(() => {
      const page = this.page();
      if (page !== null) {
        untracked(() => options.query.clampPage(page.totalPages));
      }
    });

    inject(DestroyRef).onDestroy(() => this.resource.destroy());
  }

  /** Fetches the current page again. */
  reload(): void {
    this.resource.reload();
  }

  /** Does `command` to `row`, asking first when it should. Resolves to whether it was done. */
  async run(command: RowCommand, row: TSummary): Promise<boolean> {
    const { api, noun, nameOf } = this.options;
    const name = nameOf(row);

    const ask = question(command, noun, name);
    if (ask !== null && !(await this.confirm.ask({ ...ask, cancelLabel: 'Cancel' }))) {
      return false;
    }

    this.busyState.set(row.id);
    try {
      const call = command === 'activate' ? api.activate(row.id) : command === 'deactivate' ? api.deactivate(row.id) : command === 'delete' ? api.remove(row.id) : api.restore(row.id);
      await firstValueFrom(call, { defaultValue: undefined });
      this.notifications.success(`${name} ${DONE[command]}.`);
      this.reload();
      this.options.changed?.();
      return true;
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
      return false;
    } finally {
      this.busyState.set(null);
    }
  }
}

/** Makes the rows of a record list (see {@link RecordList}). Call it where `inject()` works. */
export function injectRecordList<TSummary extends { readonly id: number }>(options: RecordListOptions<TSummary>): RecordList<TSummary> {
  return new RecordList(options);
}
