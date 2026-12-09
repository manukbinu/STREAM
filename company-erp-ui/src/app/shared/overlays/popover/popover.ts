import {
  Directive,
  ElementRef,
  TemplateRef,
  afterRenderEffect,
  booleanAttribute,
  effect,
  inject,
  input,
  model,
  output,
  untracked,
} from '@angular/core';
import { boxOf, interactiveElementOf } from '../internal/anchor';
import type { PopoverPlacement } from '../internal/positions';
import { PopoverController } from './popover-controller';

export type { PopoverPlacement } from '../internal/positions';

/** What the panel is: a small dialog, a list of choices, or a menu of actions. It is the panel's role and what the trigger announces. */
export type PopoverRole = 'dialog' | 'listbox' | 'menu';

/**
 * How the trigger opens the panel. `click` is the whole behaviour of a button that opens something: a click, Enter and Space open and
 * close it, and the Down arrow opens it. `manual` leaves all of that to the owner, who sets `erpPopoverOpen` (a select, which has
 * keyboard behaviour of its own).
 */
export type PopoverTrigger = 'click' | 'manual';

/**
 * An anchored glass panel: put it on the control that opens it and give it the template to show.
 *
 * ```html
 * <erp-button erpPopover [erpPopover]="details" erpPopoverLabel="Company details">Details</erp-button>
 * <ng-template #details> ... </ng-template>
 * ```
 *
 * It sets `aria-haspopup`, `aria-expanded` and `aria-controls` on the control, opens and closes it on a click, Enter and Space and
 * opens it with the Down arrow, and closes it on a click anywhere else, on Escape (which a modal underneath does not hear, so it stays
 * open) and when the control scrolls out of view. Focus goes back to the control when the panel closes because of something done in it;
 * it stays where the person put it when they moved on. A `dialog` panel takes focus in and keeps Tab inside, without making the rest of
 * the page inert; a `listbox` or a `menu` leaves focus to its content, which knows its items.
 *
 * The panel is glass, drawn by the CDK in the overlay container, above whatever opened it (a modal included). The library's select
 * and menu button are built on it; a feature that needs a list of choices or a menu uses those.
 */
@Directive({
  selector: '[erpPopover]',
  exportAs: 'erpPopover',
  host: {
    '(click)': 'onClick()',
    '(keydown)': 'onKeydown($event)',
  },
})
export class Popover {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  /** What the panel shows. */
  readonly template = input.required<TemplateRef<unknown>>({ alias: 'erpPopover' });
  /** Whether the panel is open; two-way. */
  readonly open = model(false, { alias: 'erpPopoverOpen' });
  readonly placement = input<PopoverPlacement>('bottom-start', { alias: 'erpPopoverPlacement' });
  /** The panel is at least as wide as the control. */
  readonly matchWidth = input(false, { alias: 'erpPopoverMatchWidth', transform: booleanAttribute });
  readonly role = input<PopoverRole>('dialog', { alias: 'erpPopoverRole' });
  /** The accessible name of the panel. A `dialog` needs one. */
  readonly label = input<string | undefined>(undefined, { alias: 'erpPopoverLabel' });
  readonly trigger = input<PopoverTrigger>('click', { alias: 'erpPopoverTrigger' });

  /** The panel appeared. */
  readonly opened = output<void>();
  /** The panel was closed, by whatever means. */
  readonly closed = output<void>();

  private readonly controller = new PopoverController({
    // Where the panel goes, and what is pressed: the wrapper component of a button has no box and no `aria-*` worth setting.
    anchor: () => boxOf(this.host),
    trigger: () => interactiveElementOf(this.host),
    template: () => this.template(),
    placement: () => this.placement(),
    matchWidth: () => this.matchWidth(),
    role: () => this.role(),
    label: () => this.label(),
    scrolls: () => true,
    opened: () => this.opened.emit(),
    closed: () => {
      this.open.set(false);
      this.closed.emit();
    },
  });

  constructor() {
    // The model is the owner's say; the controller is what shows it.
    effect(() => {
      const wanted = this.open();
      untracked(() => {
        if (!wanted) {
          this.controller.close('programmatic');
        } else if (!this.controller.open()) {
          this.open.set(false);
        }
      });
    });

    // On the control that is pressed, once the page has drawn it: for `erp-button` that is the `<button>` inside it.
    afterRenderEffect({
      write: () => {
        const control = interactiveElementOf(this.host);
        control.setAttribute('aria-haspopup', this.role());
        control.setAttribute('aria-expanded', String(this.open()));
        if (this.open()) {
          control.setAttribute('aria-controls', this.controller.panelId);
        } else {
          control.removeAttribute('aria-controls');
        }
      },
    });
  }

  /** The panel's element, while it is open. */
  get panelElement(): HTMLElement | null {
    return this.controller.panelElement;
  }

  show(): void {
    this.open.set(true);
  }

  /** Closes the panel; focus goes back to the control, as it does when something in the panel was chosen. */
  hide(): void {
    if (this.open()) {
      this.controller.close('select');
    }
  }

  toggle(): void {
    if (this.open()) {
      this.hide();
    } else {
      this.show();
    }
  }

  protected onClick(): void {
    if (this.trigger() === 'click') {
      this.toggle();
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (this.trigger() !== 'click' || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    if (event.key === 'ArrowDown' && !this.open()) {
      event.preventDefault();
      this.show();
    } else if ((event.key === 'Enter' || event.key === ' ') && event.target === this.host && !this.isNativeControl(this.host)) {
      // A native button does this itself (it sends a click); a wrapper or a plain element with a tabindex does not.
      event.preventDefault();
      this.toggle();
    }
  }

  private isNativeControl(element: HTMLElement): boolean {
    return element instanceof HTMLButtonElement || element instanceof HTMLAnchorElement || element instanceof HTMLInputElement;
  }
}
