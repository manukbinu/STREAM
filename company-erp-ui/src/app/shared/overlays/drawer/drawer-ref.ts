import { TemplateRef, signal, type Signal } from '@angular/core';
import { AsyncSubject, type Observable } from 'rxjs';
import type { DrawerConfig, DrawerHeader, DrawerSide, DrawerSize } from './drawer-types';

/**
 * The handle on an open drawer, for the component inside it (`injectDrawer()`) and for whoever opened it (`DrawerService.open()` returns it).
 * It is an abstract class so that it can be the injection token, and so that nothing of the CDK shows through it; it is the drawer's
 * counterpart of the modal's `ModalRef`, with less to it, because a drawer is for a secondary task and has no unsaved-changes question.
 */
export abstract class DrawerRef<TResult = unknown, TData = unknown> {
  abstract readonly id: string;
  abstract readonly side: DrawerSide;
  abstract readonly size: DrawerSize;
  abstract readonly data: TData;
  abstract readonly config: DrawerConfig<TData>;
  /** The ids of the title and of the description, for content that refers to them. */
  abstract readonly titleId: string;
  abstract readonly descriptionId: string;

  abstract readonly header: Signal<DrawerHeader>;
  /** The drawer is on its way out. */
  abstract readonly closing: Signal<boolean>;
  /** Emits once, with what `close()` was given (nothing if it was dismissed), when the drawer has gone; a late listener still gets it. */
  abstract readonly closed: Observable<TResult | undefined>;

  abstract updateHeader(patch: Partial<DrawerHeader>): void;

  /** Closes the drawer, with a result for whoever opened it. The close button, Escape and a press on the dimmed page do this with none. */
  abstract close(result?: TResult): void;
}

/** What a reference needs of the dialog that draws it: to close it. The CDK's `DialogRef` is one. */
export interface DrawerDialog<TResult> {
  close(result?: TResult): void;
}

/** What the service hands to a new reference: the things the abstract class does not show. */
export interface DrawerRefInit<TData> {
  readonly id: string;
  readonly config: DrawerConfig<TData>;
}

/** The real thing. Only DrawerService and the drawer shell see this; everyone else gets the `DrawerRef` above. */
export class DrawerRefImpl<TResult = unknown, TData = unknown> extends DrawerRef<TResult, TData> {
  readonly id: string;
  readonly side: DrawerSide;
  readonly size: DrawerSize;
  readonly data: TData;
  readonly config: DrawerConfig<TData>;
  readonly titleId: string;
  readonly descriptionId: string;

  private readonly headerState: ReturnType<typeof signal<DrawerHeader>>;
  private readonly closingState = signal(false);
  // An AsyncSubject keeps the answer: a listener that arrives after the drawer has gone still hears how it closed.
  private readonly closedSubject = new AsyncSubject<TResult | undefined>();

  readonly header: Signal<DrawerHeader>;
  readonly closing = this.closingState.asReadonly();
  readonly closed: Observable<TResult | undefined> = this.closedSubject.asObservable();

  /** The footer the content registered (`erpDrawerFooter`). */
  readonly footer = signal<TemplateRef<unknown> | null>(null);

  private dialog: DrawerDialog<TResult> | null = null;
  private exit: () => Promise<void> = () => Promise.resolve();
  private beforeClose: () => void = () => undefined;

  constructor(init: DrawerRefInit<TData>) {
    super();
    this.id = init.id;
    this.config = init.config;
    this.side = init.config.side ?? 'end';
    this.size = init.config.size ?? 'md';
    this.data = init.config.data as TData;
    this.titleId = `${init.id}-title`;
    this.descriptionId = `${init.id}-description`;

    const { title, description } = init.config;
    this.headerState = signal<DrawerHeader>({ title, description });
    this.header = this.headerState.asReadonly();
  }

  /** The service attaches the dialog this reference closes. */
  attach(dialog: DrawerDialog<TResult>): void {
    this.dialog = dialog;
  }

  /** The shell says how to play the exit animation; `close` waits for it. */
  setExit(exit: () => Promise<void>): void {
    this.exit = exit;
  }

  /** The service says what must be done before the dialog goes: the page behind it is given back. */
  setBeforeClose(beforeClose: () => void): void {
    this.beforeClose = beforeClose;
  }

  /** The dialog is gone: tell whoever is listening. */
  finish(result: TResult | undefined): void {
    this.closingState.set(true);
    this.closedSubject.next(result);
    this.closedSubject.complete();
  }

  updateHeader(patch: Partial<DrawerHeader>): void {
    this.headerState.update((header) => ({ ...header, ...patch }));
  }

  close(result?: TResult): void {
    if (this.closingState() || this.dialog === null) {
      return;
    }

    this.closingState.set(true);
    const dialog = this.dialog;
    void this.exit()
      .catch(() => undefined)
      .then(() => {
        // The page is given back before the dialog goes: focus returns to what opened the drawer as the dialog is taken down, and an
        // element in an inert page cannot take focus.
        this.beforeClose();
        dialog.close(result);
      });
  }
}
