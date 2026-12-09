import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT, Injector, Service, Type, afterNextRender, computed, inject, signal } from '@angular/core';
import { lastValueFrom } from 'rxjs';
import { UI_TEXT } from '../ui-text';
import { ConfirmDialog } from './confirm-dialog';
import { Modal, type ModalPayload } from './modal';
import { ModalRef, ModalRefImpl } from './modal-ref';
import { ModalSizing } from './modal-sizing';
import type { ConfirmOptions, ModalConfig, ReasonOptions } from './modal-types';
import { ReasonDialog } from './reason-dialog';

/** Record forms may be stacked this deep: a form, and a form opened from a lookup inside it. A question may be asked over either. */
const MAX_RECORD_MODALS = 2;

let nextId = 0;

/**
 * Opens modals: the one way a feature shows a record form, an edit or a view (docs/adr/0015). A feature supplies its component
 * and a config; this service supplies the glass panel, the sizing, the focus handling, the unsaved-changes question and the
 * animation.
 *
 * ```ts
 * const ref = modals.open(CompanyForm, { mode: 'create', title: 'Add company', data: { ... } });
 * const created = await lastValueFrom(ref.closed);   // what the form passed to close(), or nothing if it was dismissed
 * ```
 *
 * Inside the component, `injectModal()` returns the handle. Two record modals can be open at once (a form and one opened from it);
 * a question (`confirm`) can be asked over either.
 */
@Service()
export class ModalService {
  private readonly dialog = inject(Dialog);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly text = inject(UI_TEXT);
  private readonly stack = signal<readonly ModalRefImpl[]>([]);

  /** How many modals are open, questions included. */
  readonly openCount = computed(() => this.stack().length);

  open<TComponent, TResult = unknown, TData = unknown>(component: Type<TComponent>, config: ModalConfig<TData>): ModalRef<TResult, TData> {
    const role = config.role ?? 'dialog';
    const open = this.stack();
    if (role === 'dialog' && open.filter((modal) => modal.role === 'dialog').length >= MAX_RECORD_MODALS) {
      throw new Error(`At most ${MAX_RECORD_MODALS} modals can be open over one another. Close one, or rethink the flow.`);
    }
    if (role === 'alertdialog' && open.some((modal) => modal.role === 'alertdialog')) {
      throw new Error('Only one question can be open at a time.');
    }

    // What had focus in the modal below, if there is one, so that it can have it back (see where this modal closes).
    const focusBelow = open.length > 0 ? this.document.activeElement : null;

    const id = `erp-modal-${nextId++}`;
    const sizing = new ModalSizing();
    const ref = new ModalRefImpl<TResult, TData>({
      id,
      level: open.length,
      config,
      sizing,
      discard: () =>
        this.confirm({
          title: this.text.discardTitle,
          message: this.text.discardMessage,
          confirmLabel: this.text.discard,
          cancelLabel: this.text.keepEditing,
          tone: 'danger',
        }),
    });
    const payload: ModalPayload = {
      ref: ref as ModalRefImpl,
      component: component as Type<unknown>,
      sizing,
      parent: config.injector ?? null,
    };

    const dialogRef = this.dialog.open<TResult, ModalPayload, Modal>(Modal, {
      id,
      role,
      data: payload,
      ariaModal: true,
      ariaLabelledBy: ref.titleId,
      ariaDescribedBy: role === 'alertdialog' ? ref.descriptionId : config.description ? ref.descriptionId : null,
      // The shell draws its own dimmed page, and closing is decided by `requestClose`, not by the CDK.
      hasBackdrop: false,
      disableClose: true,
      autoFocus: false,
      restoreFocus: true,
      width: '100%',
      height: '100%',
      maxWidth: '100%',
    });

    ref.attach(dialogRef);
    open.at(-1)?.covered.set(true);
    this.stack.set([...open, ref as ModalRefImpl]);

    // Only the topmost modal hears the key.
    dialogRef.keydownEvents.subscribe((event) => {
      if (event.key === 'Escape' && !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey) {
        event.preventDefault();
        void ref.requestClose();
      }
    });
    dialogRef.closed.subscribe((result) => {
      this.stack.update((current) => current.filter((modal) => modal !== (ref as ModalRefImpl)));
      const below = this.stack().at(-1);
      below?.covered.set(false);
      ref.finish(result);

      // The CDK hands focus back as the dialog goes, but the modal below is inert until the page has rendered again, and an inert
      // element cannot take focus: so the person would be left with none, and the keyboard would start from the top of the page.
      if (below && focusBelow instanceof HTMLElement) {
        afterNextRender(
          () => {
            if (focusBelow.isConnected && !below.closing()) {
              focusBelow.focus();
            }
          },
          { injector: this.injector },
        );
      }
    });

    return ref;
  }

  /** Asks a yes or no question in a small modal. Resolves to `true` only if the person chose to go ahead. */
  async confirm(options: ConfirmOptions): Promise<boolean> {
    const ref = this.open<ConfirmDialog, boolean, ConfirmOptions>(ConfirmDialog, {
      title: options.title,
      mode: 'view',
      size: 'sm',
      role: 'alertdialog',
      data: options,
    });

    return (await lastValueFrom(ref.closed, { defaultValue: undefined })) === true;
  }

  /**
   * Asks a question that is answered in words, in a small modal over any other: resolves to the reason, trimmed, or `null` if the person
   * cancelled (the Cancel button or Escape). The answer that goes ahead cannot be pressed until the reason is more than spaces.
   */
  async askReason(options: ReasonOptions): Promise<string | null> {
    const ref = this.open<ReasonDialog, string, ReasonOptions>(ReasonDialog, {
      title: options.title,
      // A form's fields, not a record shown: in `view` every control would be read-only.
      mode: 'edit',
      size: 'sm',
      role: 'alertdialog',
      // What has been typed is not thrown away by a click on the dimmed page.
      closeOnBackdrop: false,
      data: options,
    });

    return (await lastValueFrom(ref.closed, { defaultValue: undefined })) ?? null;
  }

  /** Closes every open modal at once, without asking. For when the page they belong to is going away, such as signing out. */
  closeAll(): void {
    for (const modal of [...this.stack()].reverse()) {
      modal.close();
    }
  }
}

/**
 * The yes or no question, for a feature that has to ask before it does something it cannot undo:
 *
 * ```ts
 * if (await confirm.ask({ title: 'Delete company?', message: 'Its branches are deleted too.', confirmLabel: 'Delete', tone: 'danger' })) { ... }
 * ```
 */
@Service()
export class ConfirmService {
  private readonly modals = inject(ModalService);

  ask(options: ConfirmOptions): Promise<boolean> {
    return this.modals.confirm(options);
  }

  /**
   * The same question, answered in words: the answer that goes ahead waits for a reason that is more than spaces. Resolves to the reason, or to
   * `null` when the person cancels or presses Escape.
   *
   * ```ts
   * const reason = await confirm.askReason({ title: 'Reopen 2026?', message: 'Say why.', label: 'Reason', confirmLabel: 'Reopen' });
   * if (reason !== null) { ... }
   * ```
   */
  askReason(options: ReasonOptions): Promise<string | null> {
    return this.modals.askReason(options);
  }
}
