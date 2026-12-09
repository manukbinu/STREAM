import { Directionality } from '@angular/cdk/bidi';
import { Overlay, type OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { DOCUMENT, DestroyRef, Injector, TemplateRef, afterNextRender, inject, signal, type ComponentRef } from '@angular/core';
import { Subscription } from 'rxjs';
import { firstFocusable } from '../../modal/modal-focus';
import { uniqueId } from '../internal/ids';
import { playLeave } from '../internal/leave';
import { popoverPositions, type PopoverPlacement } from '../internal/positions';
import { PopoverPanel, type PanelRole } from './popover-panel';

/** Why a panel closed. The reason decides whether focus goes back to the trigger. */
export type PopoverCloseReason =
  | 'escape' // the Escape key
  | 'outside' // a click or tap somewhere else
  | 'toggle' // the trigger was pressed again
  | 'select' // the content did what it was opened for (an option or a menu item was chosen)
  | 'scroll' // the trigger scrolled out of view
  | 'tab' // Tab left the panel
  | 'detached' // the CDK took the overlay down (the browser navigated)
  | 'programmatic'; // whoever owns the panel closed it

/** How far from the edge of the window a panel stays. */
const VIEWPORT_MARGIN = 8;

/** Reasons that mean "the person has moved on": focus is left where they put it. */
const LEAVES_FOCUS: readonly PopoverCloseReason[] = ['outside', 'scroll', 'detached'];

export interface PopoverControllerConfig {
  /** The element whose box the panel is placed against. */
  readonly anchor: () => HTMLElement;
  /** The control that opens the panel: it gets focus back, and pressing it is not "outside". */
  readonly trigger: () => HTMLElement;
  readonly template: () => TemplateRef<unknown> | undefined;
  readonly placement: () => PopoverPlacement;
  /** Whether the panel is at least as wide as the anchor. */
  readonly matchWidth: () => boolean;
  readonly role: () => PanelRole | null;
  readonly label: () => string | undefined;
  /** Whether the panel scrolls itself. A select's list scrolls on its own, below its search box. */
  readonly scrolls: () => boolean;
  /** The panel is on screen (its content renders in a moment). */
  readonly opened: () => void;
  /** The panel has been told to go; it fades out for a moment. */
  readonly closed: (reason: PopoverCloseReason) => void;
}

/**
 * Owns one anchored glass panel in the CDK overlay container: puts it on screen next to its trigger, keeps it there, and takes it down.
 * The popover directive, the select and the menu button all open their panels through it, so that they behave the same way:
 *
 *  - Escape closes it and is not heard by anything below, so a modal under a select stays open;
 *  - a click elsewhere closes it (a click on the trigger toggles it, it does not close and reopen);
 *  - it follows the trigger when a page or a scrolling region moves, and closes when the trigger scrolls out of view;
 *  - focus goes back to the trigger when the panel closes because of something done inside it, and is left alone when the person has
 *    moved on (clicked or tabbed elsewhere);
 *  - a `dialog` panel traps Tab, lightly: it wraps round inside, and the rest of the page is not made inert.
 *
 * Create it in an injection context (a directive or component constructor).
 */
export class PopoverController {
  /** The id of the element that has the panel's role: what the trigger's `aria-controls` points at. */
  readonly panelId = uniqueId('erp-popover');

  private readonly openState = signal(false);
  /** Whether the panel is open. False as soon as it is told to go, while it fades out. */
  readonly isOpen = this.openState.asReadonly();

  private readonly config: PopoverControllerConfig;
  private readonly overlay = inject(Overlay);
  private readonly directionality = inject(Directionality);
  private readonly injector = inject(Injector);
  private readonly document = inject(DOCUMENT);

  private ref: OverlayRef | null = null;
  private panel: ComponentRef<PopoverPanel> | null = null;
  private state: 'closed' | 'open' | 'leaving' = 'closed';
  /** The CDK took the overlay down itself (navigation): there is nothing left for us to dispose. */
  private disposedByCdk = false;
  private subscriptions = new Subscription();
  private cleanups: (() => void)[] = [];
  private frame: number | null = null;

  constructor(config: PopoverControllerConfig) {
    this.config = config;
    inject(DestroyRef).onDestroy(() => this.dispose());
  }

  /** The panel's element, while there is one. */
  get panelElement(): HTMLElement | null {
    return (this.panel?.location.nativeElement as HTMLElement | undefined) ?? null;
  }

  /** Opens the panel. Returns false when there is nothing to show yet. */
  open(): boolean {
    if (this.state === 'open') {
      return true;
    }

    const template = this.config.template();
    if (!template) {
      return false;
    }

    // A panel that is still fading out is taken down at once: two panels must never share an id.
    this.finishLeaving();

    const anchor = this.config.anchor();
    const strategy = this.overlay
      .position()
      .flexibleConnectedTo(anchor)
      .withPositions(popoverPositions(this.config.placement()))
      .withFlexibleDimensions(true)
      .withGrowAfterOpen(true)
      .withPush(false)
      .withViewportMargin(VIEWPORT_MARGIN);
    const ref = this.overlay.create({
      positionStrategy: strategy,
      // Following the trigger as the page scrolls, and closing when it is gone, is done below: the CDK only hears about the window
      // and about scrolling regions that are registered with it, and a page of this application scrolls inside a region of its own.
      scrollStrategy: this.overlay.scrollStrategies.noop(),
      direction: this.directionality,
      disposeOnNavigation: true,
    });

    const panel = ref.attach(new ComponentPortal(PopoverPanel, null, this.injector));
    const width = this.config.matchWidth() ? anchor.getBoundingClientRect().width : 0;
    panel.setInput('template', template);
    panel.setInput('role', this.config.role());
    panel.setInput('label', this.config.label());
    panel.setInput('panelId', this.panelId);
    panel.setInput('minWidth', width > 0 ? `${width}px` : null);
    panel.setInput('scrolls', this.config.scrolls());

    this.ref = ref;
    this.panel = panel;
    this.state = 'open';
    this.disposedByCdk = false;
    this.openState.set(true);

    this.subscriptions.add(ref.outsidePointerEvents().subscribe((event) => this.onOutsidePointer(event)));
    // Being subscribed makes this the overlay the CDK sends key presses to, so a modal below never hears the Escape that closes us.
    this.subscriptions.add(ref.keydownEvents().subscribe((event) => this.onKeydown(event)));
    this.subscriptions.add(ref.detachments().subscribe(() => this.onDetached()));
    this.watchPlacement(anchor, panel.location.nativeElement as HTMLElement);

    if (this.config.role() === 'dialog') {
      afterNextRender(() => this.trapFocus(), { injector: this.injector });
    }

    this.config.opened();
    return true;
  }

  /** Closes the panel. `restoreFocus` overrides the rule of the reason (see the class comment). */
  close(reason: PopoverCloseReason, options: { readonly restoreFocus?: boolean } = {}): void {
    if (this.state !== 'open') {
      return;
    }

    const panel = this.panelElement;
    const active = this.document.activeElement;
    const inside = panel !== null && active !== null && panel.contains(active);
    // Focus that is inside the panel, or nowhere, would be lost with it. Focus the person has put somewhere else is theirs.
    const lost = active === null || active === this.document.body;
    const wanted = options.restoreFocus ?? !LEAVES_FOCUS.includes(reason);

    this.state = 'leaving';
    this.openState.set(false);
    this.teardown();
    if (wanted && (inside || lost)) {
      this.config.trigger().focus();
    }

    this.config.closed(reason);
    void this.leave();
  }

  toggle(): void {
    if (this.state === 'open') {
      this.close('toggle');
    } else {
      this.open();
    }
  }

  /** Puts the panel back against its anchor, for when its content changed size. */
  reposition(): void {
    this.ref?.updatePosition();
  }

  /** Takes everything down at once, with no animation and no notice. For when the owner is going away. */
  dispose(): void {
    this.teardown();
    this.finishLeaving();
    this.openState.set(false);
  }

  private async leave(): Promise<void> {
    const ref = this.ref;
    const panel = this.panelElement;
    if (panel) {
      await playLeave(panel);
    }
    // Opened again while it was fading: that opening already took this one down.
    if (this.state === 'leaving' && this.ref === ref) {
      this.finishLeaving();
    }
  }

  private finishLeaving(): void {
    const ref = this.ref;
    this.ref = null;
    this.panel = null;
    this.state = 'closed';
    if (ref && !this.disposedByCdk) {
      ref.dispose();
    }
  }

  private teardown(): void {
    this.subscriptions.unsubscribe();
    this.subscriptions = new Subscription();
    for (const cleanup of this.cleanups.splice(0)) {
      cleanup();
    }
    if (this.frame !== null) {
      cancelAnimationFrame(this.frame);
      this.frame = null;
    }
  }

  private onOutsidePointer(event: MouseEvent): void {
    const target = event.composedPath?.()[0] ?? event.target;
    if (target instanceof Node && (this.config.trigger().contains(target) || this.config.anchor().contains(target))) {
      return; // pressing the trigger toggles; the trigger's own handler does it
    }
    this.close('outside');
  }

  private onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey) {
      event.preventDefault();
      event.stopPropagation();
      this.close('escape');
    }
  }

  private onDetached(): void {
    this.disposedByCdk = true;
    this.close('detached');
  }

  /** Keeps the panel against the trigger while the page moves, and closes it once the trigger cannot be seen. */
  private watchPlacement(anchor: HTMLElement, panel: HTMLElement): void {
    const onScroll = (event: Event) => {
      // The panel scrolling is not the page moving.
      if (event.target instanceof Node && panel.contains(event.target)) {
        return;
      }
      if (this.frame === null) {
        this.frame = requestAnimationFrame(() => {
          this.frame = null;
          this.ref?.updatePosition();
        });
      }
    };
    this.document.addEventListener('scroll', onScroll, { capture: true, passive: true });
    this.cleanups.push(() => this.document.removeEventListener('scroll', onScroll, { capture: true }));

    if (typeof IntersectionObserver !== 'undefined') {
      const visibility = new IntersectionObserver((entries) => {
        if (entries.at(-1)?.isIntersecting === false) {
          this.close('scroll');
        }
      });
      visibility.observe(anchor);
      this.cleanups.push(() => visibility.disconnect());
    }

    // The content may grow after it appears (options that load, a search that filters): keep the panel where it belongs.
    if (typeof ResizeObserver !== 'undefined') {
      const size = new ResizeObserver(() => this.ref?.updatePosition());
      size.observe(panel);
      this.cleanups.push(() => size.disconnect());
    }
  }

  /**
   * A dialog panel takes focus in, and Tab goes round inside it. Nothing else on the page is made inert, so it is a light trap: the page
   * can still be reached with the pointer, and a click there closes the panel.
   *
   * It is not the CDK's focus trap. That one puts a pair of focusable elements hidden with `aria-hidden` on either side of the panel, which
   * axe rightly reports for a panel that is not modal; and its way of finding the first thing to focus asks the browser for layout. The
   * elements are found here with plain DOM queries, as the modal does.
   */
  private trapFocus(): void {
    const body = this.panelElement?.querySelector<HTMLElement>('.body');
    if (this.state !== 'open' || !body) {
      return;
    }

    (firstFocusable(body) ?? body).focus();

    const onKeydown = (event: KeyboardEvent) => {
      if (event.key !== 'Tab' || event.altKey || event.ctrlKey || event.metaKey) {
        return;
      }

      const stops = tabbablesIn(body);
      const first = stops[0];
      const last = stops.at(-1);
      const active = this.document.activeElement;
      if (!first || !last) {
        event.preventDefault(); // nothing in the panel takes focus: the focus stays where it is
        body.focus();
      } else if (event.shiftKey && (active === first || active === body)) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && active === last) {
        event.preventDefault();
        first.focus();
      }
    };
    body.addEventListener('keydown', onKeydown);
    this.cleanups.push(() => body.removeEventListener('keydown', onKeydown));
  }
}

const TABBABLE =
  'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [contenteditable]:not([contenteditable="false"]), [tabindex]:not([tabindex="-1"])';

/** What Tab stops on inside `root`, in document order: what is hidden, inert or taken out of the tab order is not. */
function tabbablesIn(root: HTMLElement): HTMLElement[] {
  return [...root.querySelectorAll<HTMLElement>(TABBABLE)].filter(
    (element) => !element.closest('[hidden], [inert], [aria-hidden="true"]') && Number(element.getAttribute('tabindex') ?? 0) >= 0,
  );
}
