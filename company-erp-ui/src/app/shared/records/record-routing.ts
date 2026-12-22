import { Location } from '@angular/common';
import { DestroyRef, Injector, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, type ParamMap } from '@angular/router';
import type { ModalMode } from '../modal/modal-types';
import { RecordModals, type RecordModalDefinition, type RecordModalHandle } from './record-modal';

export interface RecordRoutingOptions<TResult> {
  /**
   * A record was saved: the form closed the modal with it, or Save and New saved it and the modal stayed open. Not called when the modal was
   * only dismissed. The list reloads here.
   */
  readonly onSaved?: (result: TResult) => void;
  /** The modal has closed, however it closed. */
  readonly onClosed?: () => void;
  /**
   * Query parameters that belong to the open record (which tab of it is shown, say): `view(id, { tab: 'access' })` sets them, and they are taken
   * out of the address together with `view` and `edit` when the record closes.
   */
  readonly parameters?: readonly string[];
}

interface OpenRecord<TResult> {
  mode: ModalMode;
  readonly id: number | null;
  readonly handle: RecordModalHandle<TResult>;
  /** Opened because the address said so (as opposed to Add, which has no address): so the address is cleaned up when it closes. */
  readonly fromAddress: boolean;
}

const VIEW = 'view';
const EDIT = 'edit';

const parseId = (value: string | null): number | null => {
  const id = value !== null && /^[1-9]\d{0,15}$/.test(value) ? Number(value) : null;
  return id !== null && Number.isSafeInteger(id) ? id : null;
};

/**
 * Keeps a record's modal and the address together, for a list screen (docs/adr/0015): `?view=ID` and `?edit=ID` open that record over the
 * list, and a link to one works from a cold start, from a bookmark and from another person. The address is the source of truth: `view(id)`
 * and `edit(id)` only change it, and the modal follows.
 *
 *  - Opening adds a history entry, so Back closes the modal (asking first if there is unsaved work, and staying if the person says so).
 *  - Closing any other way takes that entry away again, so the history does not fill up with the same list.
 *  - A view that goes on to edit replaces its entry (`?view=5` becomes `?edit=5`).
 *  - An address that moves on to another record closes the one that is open (asking first about unsaved work) and opens the other.
 *  - Add (`create`) has no address. A link in its window to a record that is there already closes it in the same way; if the person stays, the link is taken out of the address again.
 *  - When the screen goes away (a link inside the window took the person to another page) the window closes with it and the address is left alone: it is another
 *    page's now, and stepping back in the history to clean it would bring the person straight back.
 *  - Other query parameters (page, sort, filters) are left alone.
 *
 * Create it in the list component's injection context with `injectRecordRouting`.
 */
export class RecordRouting<TRecord, TResult> {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly modals = inject(RecordModals);
  private readonly injector = inject(Injector);

  private current: OpenRecord<TResult> | null = null;
  /** The entry on top of the history is one this object added. */
  private pushed = false;
  /** The screen this belongs to has gone: the address is somebody else's now. */
  private gone = false;

  constructor(
    private readonly definition: RecordModalDefinition<TRecord, TResult>,
    private readonly options: RecordRoutingOptions<TResult>,
  ) {
    const destroyRef = inject(DestroyRef);
    this.route.queryParamMap.pipe(takeUntilDestroyed(destroyRef)).subscribe((params) => void this.follow(params));
    destroyRef.onDestroy(() => {
      // The window goes with the screen, and the address is left alone: the person has gone to another page (a link inside the window took them), and stepping back
      // in the history to take the record out of an address that is no longer theirs would bring them straight back to this screen.
      this.gone = true;
      this.current?.handle.close();
    });
  }

  /** Opens the form empty. No address. */
  create(): void {
    if (this.current === null) {
      this.start({ mode: 'create' }, false);
    }
  }

  /** Opens the record read-only: the address becomes `?view=id` (and the record's own parameters, if the screen declared them). */
  view(id: number, parameters: Readonly<Record<string, string>> = {}): void {
    this.goTo(VIEW, id, parameters);
  }

  /** Opens the record for editing: the address becomes `?edit=id`. */
  edit(id: number, parameters: Readonly<Record<string, string>> = {}): void {
    this.goTo(EDIT, id, parameters);
  }

  private goTo(kind: typeof VIEW | typeof EDIT, id: number, parameters: Readonly<Record<string, string>>): void {
    // One entry of ours at a time: a second open (a view going on to edit) replaces it.
    const add = this.current === null && !this.pushed;
    this.pushed ||= add;
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { ...(kind === VIEW ? { [VIEW]: id, [EDIT]: null } : { [EDIT]: id, [VIEW]: null }), ...parameters },
      queryParamsHandling: 'merge',
      replaceUrl: !add,
    });
  }

  /** Everything that belongs to the open record in the address, to be taken out when it closes. */
  private get ownParameters(): Record<string, null> {
    return Object.fromEntries([VIEW, EDIT, ...(this.options.parameters ?? [])].map((name) => [name, null]));
  }

  /** The address changed (or was there at the start): make the modal match it. */
  private async follow(params: ParamMap): Promise<void> {
    const editId = parseId(params.get(EDIT));
    const viewId = parseId(params.get(VIEW));
    const wanted: { readonly mode: 'view' | 'edit'; readonly id: number } | null =
      editId !== null ? { mode: EDIT, id: editId } : viewId !== null ? { mode: VIEW, id: viewId } : null;

    if (wanted === null) {
      // Back, or a link without the record: what the address opened closes. (A modal opened by Add is the person's own business.)
      const open = this.current;
      if (open?.fromAddress) {
        this.pushed = false;
        if (!(await open.handle.requestClose())) {
          // There is unsaved work and the person kept it: put the address back, in place of the entry they went back to.
          this.restore(open);
        }
      }
      return;
    }

    if (this.current !== null) {
      if (this.current.mode === wanted.mode && this.current.id === wanted.id) {
        return;
      }
      if (!(await this.current.handle.requestClose())) {
        this.restore(this.current);
        return;
      }
    }

    this.start({ mode: wanted.mode, id: wanted.id }, true);
  }

  /**
   * Whether the navigation that is arriving added an entry to the history that the list was not at: a link to `?view=5` that was clicked did
   * (going back removes it), a link opened in a new tab, a bookmark, a reload or the Back button did not.
   */
  private arrivedByNewEntry(): boolean {
    const navigation = this.router.currentNavigation?.() ?? this.router.lastSuccessfulNavigation?.();
    return navigation != null && navigation.trigger === 'imperative' && navigation.extras?.replaceUrl !== true && navigation.previousNavigation !== null;
  }

  private start(request: { readonly mode: 'create' } | { readonly mode: 'view' | 'edit'; readonly id: number }, fromAddress: boolean): void {
    if (fromAddress && !this.pushed) {
      this.pushed = this.arrivedByNewEntry();
    }

    const handle = this.modals.open(this.definition, request, {
      injector: this.injector,
      onSavedAndNew: (saved) => this.options.onSaved?.(saved as TResult),
      onModeChange: (mode, id) => {
        if (this.current !== null) {
          this.current.mode = mode;
        }
        if (id !== null) {
          void this.router.navigate([], { relativeTo: this.route, queryParams: { [VIEW]: null, [EDIT]: id }, queryParamsHandling: 'merge', replaceUrl: true });
        }
      },
    });
    const open: OpenRecord<TResult> = { mode: request.mode, id: request.mode === 'create' ? null : request.id, handle, fromAddress };
    this.current = open;

    void handle.result.then((result) => {
      if (this.current === open) {
        this.current = null;
      }
      if (result !== undefined) {
        this.options.onSaved?.(result);
      }
      this.options.onClosed?.();
      if (fromAddress && !this.gone && !this.movedOn(open)) {
        this.clearAddress();
      }
    });
  }

  /** The address names another record by now, which is why this one closed: it is that record's address, and stepping back would undo the move. */
  private movedOn(closed: OpenRecord<TResult>): boolean {
    const params = this.route.snapshot.queryParamMap;
    const named = parseId(params.get(EDIT)) ?? parseId(params.get(VIEW));
    return named !== null && named !== closed.id;
  }

  /** Takes `view` and `edit` out of the address, if they are still there. */
  private clearAddress(): void {
    const params = this.route.snapshot.queryParamMap;
    if (!params.has(VIEW) && !params.has(EDIT)) {
      this.pushed = false;
      return;
    }

    if (this.pushed) {
      // The entry this object added is on top: going back removes it and leaves the history as it was.
      this.pushed = false;
      this.location.back();
    } else {
      void this.router.navigate([], { relativeTo: this.route, queryParams: this.ownParameters, queryParamsHandling: 'merge', replaceUrl: true });
    }
  }

  /** The person stays with the window they have: the address says so again. One that Add opened has none, so what the address names is taken out of it. */
  private restore(open: OpenRecord<TResult>): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: open.id === null ? this.ownParameters : open.mode === EDIT ? { [EDIT]: open.id, [VIEW]: null } : { [VIEW]: open.id, [EDIT]: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }
}

/** Binds a record's modal to the address of the screen it is called from (a field initialiser or constructor, like `inject()`). */
export function injectRecordRouting<TRecord, TResult = TRecord>(
  definition: RecordModalDefinition<TRecord, TResult>,
  options: RecordRoutingOptions<TResult> = {},
): RecordRouting<TRecord, TResult> {
  return new RecordRouting(definition, options);
}
