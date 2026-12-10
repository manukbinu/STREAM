import { OverlayContainer } from '@angular/cdk/overlay';
import { DOCUMENT, Component, DestroyRef, ElementRef, afterRenderEffect, computed, effect, inject, linkedSignal, untracked, viewChild } from '@angular/core';
import { UI_TEXT } from '../../ui-text';
import { NotificationService, type Toast, type ToastTone } from './notification-service';
import { ToastHostRegistry } from './toast-host-registry';
import { ToastItem } from './toast';

/** A toast the host is showing: the toast, and whether it has been dismissed and is on its way out. */
interface ShownToast {
  readonly toast: Toast;
  readonly leaving: boolean;
}

/** Warnings and errors interrupt the screen reader; the rest wait for it to finish what it is saying. */
const INTERRUPTS: readonly ToastTone[] = ['warning', 'danger'];

/**
 * Draws the toasts of `NotificationService` at the bottom end of the window, above everything else, and announces them to screen readers.
 * Put one in the application's root template; nothing else in the application draws toasts. (A second host stays empty while the first
 * exists, so a page that carries its own, like the UI kit, never shows a toast twice.)
 *
 * What it does for a toast, which the service (that only holds the list) does not:
 *  - each toast goes by itself after its `duration` (`null` stays), and its clock stops while the pointer or the keyboard focus is on it;
 *  - Escape in a toast dismisses it; running its action runs it and dismisses it;
 *  - it is announced once, in two live regions that exist before the first toast, so the first announcement is not missed: polite for
 *    information and success, assertive for warnings and errors. The toasts on screen are not live themselves, so they are not read again.
 *
 * The live regions are moved to the end of `<body>`. An open modal hides every other child of `<body>` from screen readers, so regions
 * inside the application would say nothing while a modal is open, which is exactly when "Saved" and "Save and New" need to be heard.
 *
 * The toasts are drawn in the browser's top layer, like the modals, menus and tooltips of the CDK (version 22 draws every overlay as a
 * native popover): `z-index` cannot lift anything above those, so a toast in the page itself would sit under the dimmed page of a modal,
 * unreadable and out of reach, when a form saves and says so. The layer is raised to the top whenever a toast arrives and whenever a
 * modal or a list opens, except a tooltip, which the layer scale puts above a toast. Where the browser has no top layer, the layer scale
 * (`--erp-z-toast`) does the work, as it always did.
 */
@Component({
  selector: 'erp-toast-host',
  imports: [ToastItem],
  templateUrl: './toast-host.html',
  styleUrl: './toast-host.scss',
})
export class ToastHost {
  private readonly notifications = inject(NotificationService);
  private readonly registry = inject(ToastHostRegistry);
  private readonly document = inject(DOCUMENT);
  private readonly identity = Symbol('erp-toast-host');
  protected readonly text = inject(UI_TEXT);

  protected readonly primary = computed(() => this.registry.isPrimary(this.identity));

  /**
   * What is on screen: every toast the service holds, plus the ones that were just dismissed and are still fading out. A toast keeps its
   * place in the list while it fades, so the others do not jump.
   */
  protected readonly items = linkedSignal<readonly Toast[], readonly ShownToast[]>({
    source: this.notifications.toasts,
    computation: (toasts, previous) => {
      const before = previous?.value ?? [];
      const current = new Set(toasts.map((toast) => toast.id));
      const known = new Set(before.map((item) => item.toast.id));
      return [
        ...before.map((item) => (current.has(item.toast.id) ? item : { toast: item.toast, leaving: true })),
        ...toasts.filter((toast) => !known.has(toast.id)).map((toast) => ({ toast, leaving: false })),
      ];
    },
  });

  protected readonly polite = computed(() => this.announced(false));
  protected readonly assertive = computed(() => this.announced(true));

  private readonly announcer = viewChild<ElementRef<HTMLElement>>('announcer');

  /** The live regions, once they are in <body>. */
  private moved: HTMLElement | null = null;

  private readonly layer = viewChild<ElementRef<HTMLElement>>('layer');
  private readonly overlays = inject(OverlayContainer);
  /** The newest toast that the layer was raised for, so that it is raised once for each. */
  private raisedFor = 0;
  private watcher: MutationObserver | undefined;

  constructor() {
    this.registry.register(this.identity);
    inject(DestroyRef).onDestroy(() => {
      this.registry.unregister(this.identity);
      this.watcher?.disconnect();
      // They are no longer inside the host, so the page does not take them down with it.
      this.moved?.remove();
    });

    // The layer is shown, and raised as each toast arrives, once the page has drawn it; and put away when there is nothing to show.
    afterRenderEffect({
      write: () => {
        const layer = this.layer()?.nativeElement;
        const items = this.items();
        if (!layer) {
          return;
        }

        if (items.length === 0) {
          this.raisedFor = 0;
          this.watcher?.disconnect();
          this.watcher = undefined;
          this.hideLayer(layer);
          return;
        }

        const newest = Math.max(...items.map((item) => item.toast.id));
        if (newest !== this.raisedFor) {
          this.raisedFor = newest;
          this.raiseLayer(layer);
        }
        this.watchOverlays(layer);
      },
    });

    // Out of the application and into <body>, where an open modal does not hide it (see the class comment).
    effect(() => {
      const announcer = this.announcer()?.nativeElement;
      if (announcer) {
        untracked(() => {
          this.document.body.append(announcer);
          this.moved = announcer;
        });
      }
    });
  }

  protected dismiss(id: number): void {
    this.notifications.dismiss(id);
  }

  /** The toast has finished fading out. */
  protected remove(id: number): void {
    this.items.update((items) => items.filter((item) => item.toast.id !== id || !item.leaving));
  }

  /** What a screen reader hears for a toast: its title, then its message. */
  protected announcement(toast: Toast): string {
    return toast.title ? `${toast.title}. ${toast.message}` : toast.message;
  }

  /** A modal or a list that opens while toasts are on screen goes above them, unless the layer is raised again: so it is. */
  private watchOverlays(layer: HTMLElement): void {
    if (this.watcher || typeof MutationObserver === 'undefined') {
      return;
    }

    this.watcher = new MutationObserver((records) => {
      const added = records.flatMap((record) => [...record.addedNodes]).filter((node): node is HTMLElement => node instanceof HTMLElement);
      // A tooltip is above a toast on the layer scale (`--erp-z-tooltip`); a modal, a menu and a list are below it.
      if (added.some((node) => node.querySelector('erp-tooltip-panel') === null)) {
        this.raiseLayer(layer);
      }
    });
    this.watcher.observe(this.overlays.getContainerElement(), { childList: true });
  }

  /**
   * Puts the layer on top of the top layer: an element is added to it when it is shown, so hiding it and showing it again moves it to the
   * end. Whatever has the focus in it keeps it.
   */
  private raiseLayer(layer: HTMLElement): void {
    if (typeof layer.showPopover !== 'function') {
      return;
    }

    const focused = this.document.activeElement;
    const keep = focused instanceof HTMLElement && layer.contains(focused) ? focused : null;
    try {
      layer.hidePopover();
    } catch {
      // It was not showing: there is nothing to put away.
    }
    try {
      layer.showPopover();
    } catch {
      // The browser would not show it (it is not in the page yet): the layer scale keeps it above the rest.
    }
    keep?.focus({ preventScroll: true });
  }

  private hideLayer(layer: HTMLElement): void {
    if (typeof layer.hidePopover !== 'function') {
      return;
    }
    try {
      layer.hidePopover();
    } catch {
      // It was not showing.
    }
  }

  private announced(interrupting: boolean): readonly Toast[] {
    return this.items()
      .filter((item) => !item.leaving && INTERRUPTS.includes(item.toast.tone) === interrupting)
      .map((item) => item.toast);
  }
}
