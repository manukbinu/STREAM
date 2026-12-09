import { TemplateRef, computed, signal, type Signal } from '@angular/core';
import { AsyncSubject, Subject, type Observable } from 'rxjs';
import type { ModalSizing } from './modal-sizing';
import type { ModalConfig, ModalHeader, ModalMode, ModalSize } from './modal-types';

/**
 * The handle on an open modal, for the component inside it (`injectModal()`) and for whoever opened it (`ModalService.open()`
 * returns it). It is an abstract class so that it can be the injection token, and so that nothing of the CDK shows through it.
 *
 * The three things a form tells it: `setDirty` when the person has changed something (closing then asks first), `setBusy` while
 * it is saving (closing is refused, and nothing can be submitted twice), and `close(result)` when it is done.
 */
export abstract class ModalRef<TResult = unknown, TData = unknown> {
  abstract readonly id: string;
  /** 0 for a modal opened over the page, 1 for one opened over another modal. */
  abstract readonly level: number;
  abstract readonly mode: ModalMode;
  abstract readonly data: TData;
  abstract readonly config: ModalConfig<TData>;
  /** The ids of the title and of the description, for content that refers to them (`aria-describedby` on a field, say). */
  abstract readonly titleId: string;
  abstract readonly descriptionId: string;

  abstract readonly header: Signal<ModalHeader>;
  /** The size in force: what the config asked for, or what the content weighed once it had rendered. */
  abstract readonly size: Signal<ModalSize>;
  /** Something has been changed and not saved. */
  abstract readonly dirty: Signal<boolean>;
  /** A save is in progress. */
  abstract readonly busy: Signal<boolean>;
  /** The modal is on its way out. */
  abstract readonly closing: Signal<boolean>;

  /** Emits once, with what `close()` was given (nothing if it was dismissed), when the modal has gone; a late listener still gets it. */
  abstract readonly closed: Observable<TResult | undefined>;
  /** Emits each time `notifySaved` is called: a record was saved and the modal is still open (Save and New). */
  abstract readonly saved: Observable<unknown>;

  abstract updateHeader(patch: Partial<ModalHeader>): void;
  abstract setDirty(dirty?: boolean): void;
  abstract setBusy(busy: boolean): void;
  abstract notifySaved(value?: unknown): void;

  /** Closes the modal now, with a result for whoever opened it. It never asks: use `requestClose` for a close the person asked for. */
  abstract close(result?: TResult): void;

  /**
   * What a close button, the Escape key and Cancel do. Refused while a save is in progress. If there are unsaved changes, asks
   * whether to discard them first. Resolves to whether the modal closed.
   */
  abstract requestClose(): Promise<boolean>;
}

/** What the service hands to a new reference: the things the abstract class does not show. */
export interface ModalRefInit<TData> {
  readonly id: string;
  readonly level: number;
  readonly config: ModalConfig<TData>;
  readonly sizing: ModalSizing;
  /** Asks whether unsaved changes may be thrown away. */
  readonly discard: () => Promise<boolean>;
}

/** What a reference needs of the dialog that draws it: to close it. The CDK's `DialogRef` is one. */
export interface ModalDialog<TResult> {
  close(result?: TResult): void;
}

/** The real thing. Only ModalService and the modal shell see this; everyone else gets the `ModalRef` above. */
export class ModalRefImpl<TResult = unknown, TData = unknown> extends ModalRef<TResult, TData> {
  readonly id: string;
  readonly level: number;
  readonly mode: ModalMode;
  readonly data: TData;
  readonly config: ModalConfig<TData>;
  readonly role: 'dialog' | 'alertdialog';
  readonly titleId: string;
  readonly descriptionId: string;
  /** Whether a click on the dimmed page closes it. */
  readonly closesOnBackdrop: boolean;

  private readonly headerState: ReturnType<typeof signal<ModalHeader>>;
  private readonly dirtyState = signal(false);
  private readonly busyState = signal(false);
  private readonly closingState = signal(false);
  // An AsyncSubject keeps the answer: a listener that arrives after the modal has gone still hears how it closed.
  private readonly closedSubject = new AsyncSubject<TResult | undefined>();
  private readonly savedSubject = new Subject<unknown>();

  readonly header: Signal<ModalHeader>;
  readonly size: Signal<ModalSize>;
  readonly dirty = this.dirtyState.asReadonly();
  readonly busy = this.busyState.asReadonly();
  readonly closing = this.closingState.asReadonly();
  readonly closed: Observable<TResult | undefined> = this.closedSubject.asObservable();
  readonly saved: Observable<unknown> = this.savedSubject.asObservable();

  /** Another modal is open over this one, so this one is inert. Written by the service. */
  readonly covered = signal(false);
  /** The footer the content registered (`erpModalFooter`). */
  readonly footer = signal<TemplateRef<unknown> | null>(null);

  private dialog: ModalDialog<TResult> | null = null;
  private exit: () => Promise<void> = () => Promise.resolve();
  private readonly discard: () => Promise<boolean>;

  constructor(init: ModalRefInit<TData>) {
    super();
    this.id = init.id;
    this.level = init.level;
    this.config = init.config;
    this.mode = init.config.mode ?? 'create';
    this.data = init.config.data as TData;
    this.role = init.config.role ?? 'dialog';
    this.titleId = `${init.id}-title`;
    this.descriptionId = `${init.id}-description`;
    this.closesOnBackdrop = init.config.closeOnBackdrop ?? (this.mode === 'view' || this.role === 'alertdialog');
    this.discard = init.discard;

    const { title, description, recordLabel, status } = init.config;
    this.headerState = signal<ModalHeader>({ title, description, recordLabel, status });
    this.header = this.headerState.asReadonly();

    const requested = init.config.size ?? 'auto';
    this.size = requested === 'auto' ? computed<ModalSize>(() => init.sizing.resolved()) : signal<ModalSize>(requested).asReadonly();
  }

  /** The service attaches the dialog this reference closes. */
  attach(dialog: ModalDialog<TResult>): void {
    this.dialog = dialog;
  }

  /** The shell says how to play the exit animation; `close` waits for it. */
  setExit(exit: () => Promise<void>): void {
    this.exit = exit;
  }

  /** The dialog is gone: tell whoever is listening. */
  finish(result: TResult | undefined): void {
    this.closingState.set(true);
    this.closedSubject.next(result);
    this.closedSubject.complete();
    this.savedSubject.complete();
  }

  updateHeader(patch: Partial<ModalHeader>): void {
    this.headerState.update((header) => ({ ...header, ...patch }));
  }

  setDirty(dirty = true): void {
    this.dirtyState.set(dirty);
  }

  setBusy(busy: boolean): void {
    this.busyState.set(busy);
  }

  notifySaved(value?: unknown): void {
    this.savedSubject.next(value);
  }

  close(result?: TResult): void {
    if (this.closingState() || this.dialog === null) {
      return;
    }

    this.closingState.set(true);
    const dialog = this.dialog;
    void this.exit()
      .catch(() => undefined)
      .then(() => dialog.close(result));
  }

  async requestClose(): Promise<boolean> {
    if (this.closingState()) {
      return true;
    }
    if (this.busyState()) {
      return false;
    }
    if (this.dirtyState() && !(await this.discard())) {
      return false;
    }

    this.close();
    return true;
  }
}
