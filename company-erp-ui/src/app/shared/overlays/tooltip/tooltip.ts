import { AriaDescriber } from '@angular/cdk/a11y';
import { Directionality } from '@angular/cdk/bidi';
import { Overlay, type OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { DOCUMENT, DestroyRef, Directive, ElementRef, Injector, Service, afterRenderEffect, booleanAttribute, effect, inject, input, untracked } from '@angular/core';
import { Subscription } from 'rxjs';
import { boxOf, interactiveElementOf } from '../internal/anchor';
import { playLeave } from '../internal/leave';
import { tooltipPositions, type TooltipPlacement } from '../internal/positions';
import { TooltipPanel } from './tooltip-panel';

export type { TooltipPlacement } from '../internal/positions';

/** How long the pointer rests on an element before its tooltip appears. */
export const TOOLTIP_SHOW_DELAY_MS = 400;
/** How long a tooltip waits after the pointer leaves, so that the pointer can cross the gap onto the tooltip. */
export const TOOLTIP_HIDE_DELAY_MS = 100;
/** Right after one tooltip has gone, the next one appears at once: moving along a row of buttons should not make anyone wait each time. */
export const TOOLTIP_WARM_MS = 500;

const VIEWPORT_MARGIN = 8;

/** What all the tooltips of an application share: when one last went. A service, not a variable, so each test (and each application) has its own. */
@Service()
class TooltipWarmth {
  lastHiddenAt = Number.NEGATIVE_INFINITY;
}

/** Whether the keyboard put the focus there. A click puts the focus on a button too, and a tooltip is not wanted then. */
function isFocusVisible(element: Element): boolean {
  try {
    return element.matches(':focus-visible');
  } catch {
    return true; // a browser too old to know the selector: a tooltip on focus is the safe side
  }
}

/**
 * A short explanation of an element, for a person who does not know what it is: `<erp-icon-button erpTooltip="Collapse menu" ...>`.
 *
 * It appears when the pointer rests on the element and when the keyboard puts the focus there (not when a click does), and goes when
 * the pointer or the focus leaves, on Escape, on a click and when anything scrolls. It never appears for a finger: on a touch screen
 * there is no hover, and a tooltip that appeared on touch would cover what was touched. While it is on screen the pointer may move
 * onto it without it going, and Escape dismisses it, as WCAG 1.4.13 asks.
 *
 * It supplements the accessible name, it never replaces it: an icon-only button has its `label` and the tooltip repeats or adds to
 * it. The text is attached to the element as its description (`aria-describedby`), so a screen reader has it whether or not the
 * tooltip is on screen.
 *
 * A button that is natively `disabled` receives no pointer events in some browsers, so it cannot show a tooltip: to explain why
 * something is unavailable, put the tooltip on a wrapper, or use a control that is `aria-disabled`, such as a button switched off for
 * lack of permission.
 */
@Directive({
  selector: '[erpTooltip]',
  host: {
    '(pointerenter)': 'onPointerEnter($event)',
    '(pointerleave)': 'onPointerLeave($event)',
    // `focusin` and not `focus`: the host of a shared component is not what takes the focus, the control inside it is.
    '(focusin)': 'onFocusIn($event)',
    '(focusout)': 'onFocusOut()',
    '(click)': 'hide()',
  },
})
export class Tooltip {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly overlay = inject(Overlay);
  private readonly directionality = inject(Directionality);
  private readonly describer = inject(AriaDescriber);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly warmth = inject(TooltipWarmth);

  /** What the tooltip says. */
  readonly text = input('', { alias: 'erpTooltip' });
  readonly placement = input<TooltipPlacement>('top', { alias: 'erpTooltipPlacement' });
  /** No tooltip, for when there is nothing to explain at the moment. */
  readonly disabled = input(false, { alias: 'erpTooltipDisabled', transform: booleanAttribute });
  /**
   * Whether the text is also the element's description for a screen reader (the default). Turn it off where the tooltip only repeats what the element is
   * already called, as a row of icons does with its names: a screen reader would otherwise say every name twice.
   */
  readonly describes = input(true, { alias: 'erpTooltipDescribes', transform: booleanAttribute });

  private ref: OverlayRef | null = null;
  private panelElement: HTMLElement | null = null;
  private subscriptions = new Subscription();
  private cleanup: (() => void) | null = null;
  private showTimer: ReturnType<typeof setTimeout> | undefined;
  private hideTimer: ReturnType<typeof setTimeout> | undefined;
  /** Why the tooltip is wanted. It goes when none of these is true any more. */
  private hovered = false;
  private focused = false;
  private overPanel = false;

  constructor() {
    // The description, on the control that is pressed and read: for `erp-icon-button` the `<button>` inside it, drawn in a moment.
    afterRenderEffect({
      write: (onCleanup) => {
        const text = this.text();
        if (this.disabled() || !text || !this.describes()) {
          return;
        }
        const control = interactiveElementOf(this.host);
        this.describer.describe(control, text);
        onCleanup(() => this.describer.removeDescription(control, text));
      },
    });

    // Nothing to say, or switched off: whatever is on screen goes.
    effect(() => {
      if (this.disabled() || !this.text()) {
        untracked(() => this.hide());
      }
    });

    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.showTimer);
      clearTimeout(this.hideTimer);
      this.teardown();
      this.ref?.dispose();
      this.ref = null;
    });
  }

  protected onPointerEnter(event: PointerEvent): void {
    // A finger is not a hover.
    if (event.pointerType === 'touch') {
      return;
    }
    this.hovered = true;
    this.schedule();
  }

  protected onPointerLeave(event: PointerEvent): void {
    if (event.pointerType === 'touch') {
      return;
    }
    this.hovered = false;
    this.schedule();
  }

  protected onFocusIn(event: FocusEvent): void {
    if (event.target instanceof Element && isFocusVisible(event.target)) {
      this.focused = true;
      this.schedule();
    }
  }

  protected onFocusOut(): void {
    this.focused = false;
    this.schedule();
  }

  /** Takes the tooltip down at once, and forgets why it was wanted: a click means the person has got what they came for. */
  protected hide(): void {
    this.hovered = false;
    this.focused = false;
    this.overPanel = false;
    clearTimeout(this.showTimer);
    clearTimeout(this.hideTimer);
    this.dismiss();
  }

  /** Brings the tooltip in line with why it is wanted. */
  private schedule(): void {
    const wanted = this.hovered || this.focused || this.overPanel;
    if (wanted) {
      clearTimeout(this.hideTimer);
      if (this.ref || this.disabled() || !this.text()) {
        return;
      }

      clearTimeout(this.showTimer);
      // The keyboard gets its tooltip at once; the pointer waits, unless a tooltip has only just gone.
      const recently = Date.now() - this.warmth.lastHiddenAt < TOOLTIP_WARM_MS;
      const delay = this.focused || recently ? 0 : TOOLTIP_SHOW_DELAY_MS;
      this.showTimer = setTimeout(() => this.show(), delay);
    } else {
      clearTimeout(this.showTimer);
      clearTimeout(this.hideTimer);
      this.hideTimer = setTimeout(() => this.dismiss(), TOOLTIP_HIDE_DELAY_MS);
    }
  }

  private show(): void {
    if (this.ref || this.disabled() || !this.text()) {
      return;
    }

    const strategy = this.overlay
      .position()
      .flexibleConnectedTo(boxOf(this.host))
      .withPositions(tooltipPositions(this.placement()))
      .withFlexibleDimensions(false)
      .withPush(false)
      .withViewportMargin(VIEWPORT_MARGIN);
    const ref = this.overlay.create({
      positionStrategy: strategy,
      scrollStrategy: this.overlay.scrollStrategies.noop(),
      direction: this.directionality,
    });
    // On its own layer of the scale, above a modal, a menu and a list that are drawn in the same container.
    ref.hostElement.style.zIndex = 'var(--erp-z-tooltip)';

    const panel = ref.attach(new ComponentPortal(TooltipPanel, null, this.injector));
    panel.setInput('text', this.text());
    this.ref = ref;
    this.panelElement = panel.location.nativeElement as HTMLElement;

    this.subscriptions.add(
      panel.instance.hovered.subscribe((over) => {
        this.overPanel = over;
        this.schedule();
      }),
    );
    // Being subscribed makes the tooltip the overlay the CDK sends key presses to: Escape goes to it, and not to a modal below.
    this.subscriptions.add(
      ref.keydownEvents().subscribe((event) => {
        if (event.key === 'Escape') {
          event.preventDefault();
          event.stopPropagation();
          this.hide();
        }
      }),
    );

    // Anything that scrolls moves what the tooltip is about away from it.
    const onScroll = () => this.hide();
    this.document.addEventListener('scroll', onScroll, { capture: true, passive: true });
    this.cleanup = () => this.document.removeEventListener('scroll', onScroll, { capture: true });
  }

  /** Fades the tooltip out and takes it down. */
  private dismiss(): void {
    const ref = this.ref;
    if (!ref) {
      return;
    }

    const panel = this.panelElement;
    this.ref = null;
    this.panelElement = null;
    this.teardown();
    this.warmth.lastHiddenAt = Date.now();
    void (panel ? playLeave(panel) : Promise.resolve()).then(() => ref.dispose());
  }

  private teardown(): void {
    this.subscriptions.unsubscribe();
    this.subscriptions = new Subscription();
    this.cleanup?.();
    this.cleanup = null;
  }
}
