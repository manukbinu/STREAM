import { OverlayContainer } from '@angular/cdk/overlay';
import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT, Service, Type, computed, inject, signal } from '@angular/core';
import { ModalService } from '../../modal/modal-service';
import { Drawer, type DrawerPayload } from './drawer';
import { DrawerRef, DrawerRefImpl } from './drawer-ref';
import type { DrawerConfig } from './drawer-types';
import { makePageInert } from './inert-page';

let nextId = 0;

/**
 * Opens drawers: a glass sheet that comes in from an edge of the window over the page, for a secondary task that does not need a record's
 * whole modal (the filters of a list on a phone, the working-context sheet).
 *
 * ```ts
 * const ref = drawers.open(ContextSheet, { title: 'Working context', side: 'end', size: 'md', data: { ... } });
 * const choice = await lastValueFrom(ref.closed);   // what the sheet passed to close(), or nothing if it was dismissed
 * ```
 *
 * Inside the component, `injectDrawer()` returns the handle, and a template marked `erpDrawerFooter` is the footer. The drawer is the
 * modal's lighter relative and works the same way where it can: it is a CDK dialog, so it traps focus, returns it to what opened the
 * drawer, and tells a screen reader that the rest of the page is out of reach; it also makes the page inert. The body scrolls and is flat;
 * the glass is the sheet's own. Escape, the close button and a press on the dimmed page close it, and there is no question asked: a drawer
 * is not where a record is edited.
 *
 * Two rules, each with a clear error: **one drawer at a time** (a second one is refused), and **never over a modal**. A drawer over a record
 * modal is a design smell, since the modal is already the secondary layer; do the task in the modal, or close it first. A modal over a
 * drawer is fine: a question can be asked from a drawer.
 */
@Service()
export class DrawerService {
  private readonly dialog = inject(Dialog);
  private readonly document = inject(DOCUMENT);
  private readonly overlays = inject(OverlayContainer);
  private readonly modals = inject(ModalService);
  private readonly current = signal<DrawerRefImpl | null>(null);

  /** Whether a drawer is open. */
  readonly isOpen = computed(() => this.current() !== null);

  open<TComponent, TResult = unknown, TData = unknown>(component: Type<TComponent>, config: DrawerConfig<TData>): DrawerRef<TResult, TData> {
    if (this.modals.openCount() > 0) {
      throw new Error(
        'A drawer cannot be opened over a modal: it would be a layer over a layer. Do the task in the modal, or close the modal first.',
      );
    }
    if (this.current() !== null) {
      throw new Error('Only one drawer can be open at a time. Close the one that is open before opening another.');
    }

    const id = `erp-drawer-${nextId++}`;
    const ref = new DrawerRefImpl<TResult, TData>({ id, config });
    const payload: DrawerPayload = { ref: ref as DrawerRefImpl, component: component as Type<unknown>, parent: config.injector ?? null };
    this.current.set(ref as DrawerRefImpl);

    // What had the focus is what gets it back. It is noted before the page goes inert, because a browser takes the focus from an element
    // that becomes inert, and the CDK, which would note it when the drawer is made, would find the page's body there.
    const active = this.document.activeElement;
    const opener = active instanceof HTMLElement && active !== this.document.body ? active : null;

    // The page is out of reach from the moment the drawer is asked for, and given back before it goes.
    const givePageBack = makePageInert(this.document, this.overlays.getContainerElement());
    ref.setBeforeClose(givePageBack);

    let dialogRef;
    try {
      dialogRef = this.dialog.open<TResult, DrawerPayload, Drawer>(Drawer, {
        id,
        role: 'dialog',
        data: payload,
        ariaModal: true,
        ariaLabelledBy: ref.titleId,
        ariaDescribedBy: config.description ? ref.descriptionId : null,
        // The shell draws its own dimmed page, and closing is decided by the drawer, not by the CDK.
        hasBackdrop: false,
        disableClose: true,
        autoFocus: false,
        restoreFocus: opener ?? true,
        width: '100%',
        height: '100%',
        maxWidth: '100%',
      });
    } catch (error) {
      // Nothing opened, so nothing may be left behind: not the page's inertness, and not the claim to be the one drawer.
      givePageBack();
      this.current.set(null);
      throw error;
    }

    ref.attach(dialogRef);

    // Only the topmost layer hears the key: a list open in the drawer takes the Escape that closes it, and the drawer stays.
    dialogRef.keydownEvents.subscribe((event) => {
      if (event.key === 'Escape' && !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey) {
        event.preventDefault();
        ref.close();
      }
    });
    dialogRef.closed.subscribe((result) => {
      // However it went (by `close`, or because the browser navigated), the page is given back, once.
      givePageBack();
      this.current.set(null);
      ref.finish(result);
    });

    return ref;
  }

  /** Closes the drawer that is open, without more ado. For when the page it belongs to is going away, such as signing out. */
  closeAll(): void {
    this.current()?.close();
  }
}
