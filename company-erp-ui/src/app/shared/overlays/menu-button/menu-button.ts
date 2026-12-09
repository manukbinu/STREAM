import { Component, DestroyRef, ElementRef, Injector, TemplateRef, afterNextRender, computed, inject, input, output, viewChild } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { uniqueId } from '../internal/ids';
import { ListNavigation } from '../internal/list-navigation';
import type { PopoverPlacement } from '../internal/positions';
import { PopoverController } from '../popover/popover-controller';

/** One entry in a menu. */
export interface MenuItem {
  /** What `itemSelected` reports. */
  readonly id: string;
  readonly label: string;
  /** A quieter line under the label, for a word about the entry: why it is switched off. A screen reader has it as the entry's description. */
  readonly description?: string;
  readonly icon?: IconName;
  readonly disabled?: boolean;
  /** `danger` is for what cannot be taken back: it is drawn in the danger colour, with its icon and text, never colour alone. */
  readonly tone?: 'default' | 'danger';
  /** A line is drawn above it: for a group of entries that belong together (sign out, delete). */
  readonly separatorBefore?: boolean;
}

/**
 * How the control that opens the menu looks:
 *  - `icon`: a square, flat button for an icon (the three dots of a row's menu). This is the look when nothing is put inside.
 *  - `ghost`: a flat button that hugs what is put inside it, text and an icon.
 *  - `plain`: no button drawn at all, just what is put inside it (an avatar), with a focus ring that follows its outline.
 * Without a `variant`, it is `icon` when nothing is put inside and `plain` when something is.
 */
export type MenuButtonVariant = 'icon' | 'ghost' | 'plain';

/**
 * A button that opens a menu of actions: the account menu in the top bar, the actions of a row. What is put inside the element is what
 * the button shows (an avatar, an icon, some words); with nothing inside, it shows three dots.
 *
 * ```html
 * <erp-menu-button label="Account menu" [items]="items" heading="Ada Lovelace" description="ada@example.com" (itemSelected)="run($event)">
 *   <erp-avatar name="Ada Lovelace" />
 * </erp-menu-button>
 * ```
 *
 * It follows the WAI-ARIA menu button: Enter, Space or Down opens the menu with the first item focused (Up opens it on the last);
 * the arrows go round the items, Home and End go to the ends, typing jumps to an item, Enter or Space chooses it, Escape closes the
 * menu and brings the focus back to the button, and Tab closes it and moves on. A disabled item is skipped. The heading and the
 * description at the top say who the menu is about and are not items. The menu is a glass panel whose rows are flat, drawn in the
 * overlay container, so it opens above whatever is under it, a modal included.
 */
@Component({
  selector: 'erp-menu-button',
  imports: [Icon],
  templateUrl: './menu-button.html',
  styleUrl: './menu-button.scss',
})
export class MenuButton {
  private readonly injector = inject(Injector);

  readonly items = input<readonly MenuItem[]>([]);
  /** The accessible name of the button and of the menu. It says what the menu is ("Account menu"), not what the button looks like. */
  readonly label = input.required<string>();
  /** The first line at the top of the menu: who it is about. Not an item. */
  readonly heading = input<string | undefined>(undefined);
  /** A quieter line under the heading. */
  readonly description = input<string | undefined>(undefined);
  readonly placement = input<PopoverPlacement>('bottom-end');
  readonly variant = input<MenuButtonVariant | undefined>(undefined);
  /** `sm` is for a row of a table, where a button as tall as a form control would make the row taller. */
  readonly size = input<'sm' | 'md'>('md');

  /** The `id` of the item that was chosen. */
  readonly itemSelected = output<MenuItem['id']>();

  private readonly triggerRef = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly menuTemplate = viewChild.required<TemplateRef<unknown>>('menu');

  private readonly uid = uniqueId('erp-menu');
  protected readonly menuId = `${this.uid}-menu`;
  protected readonly headingId = `${this.uid}-heading`;

  private readonly popover = new PopoverController({
    anchor: () => this.triggerRef().nativeElement,
    trigger: () => this.triggerRef().nativeElement,
    template: () => this.menuTemplate(),
    placement: () => this.placement(),
    matchWidth: () => false,
    // The heading is not part of the menu, so the panel has no role: the list of items inside it is the menu.
    role: () => null,
    label: () => undefined,
    scrolls: () => true,
    opened: () => undefined,
    closed: () => this.nav.clear(),
  });
  protected readonly open = this.popover.isOpen;

  /** The items go round: a menu has no ends. */
  protected readonly nav = new ListNavigation(() => this.items(), { wrap: true });
  protected readonly hasHeader = computed(() => Boolean(this.heading() || this.description()));

  constructor() {
    inject(DestroyRef).onDestroy(() => this.nav.destroy());
  }

  /** Puts the focus on the button. */
  focus(): void {
    this.triggerRef().nativeElement.focus();
  }

  protected onTriggerClick(): void {
    if (this.open()) {
      this.popover.close('toggle');
    } else {
      this.show('first');
    }
  }

  protected onTriggerKeydown(event: KeyboardEvent): void {
    if (this.open() || event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    // Enter and Space press the button, which opens the menu through the click above.
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      this.show('first');
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      this.show('last');
    }
  }

  protected onMenuKeydown(event: KeyboardEvent): void {
    if (event.key === 'Tab') {
      // The focus goes back to the button first, so that Tab goes on from the button and not from a menu far away in the page.
      this.popover.close('tab', { restoreFocus: true });
      return;
    }

    if (this.nav.handleKey(event)) {
      event.preventDefault();
      this.focusActive();
    } else if (event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey) {
      event.preventDefault();
      if (this.nav.typeahead(event.key)) {
        this.focusActive();
      }
    }
  }

  protected activate(item: MenuItem): void {
    if (item.disabled) {
      return;
    }

    // The focus goes back to the button before the action runs, so that an action that moves the focus (it opens a modal) keeps it.
    this.popover.close('select');
    this.itemSelected.emit(item.id);
  }

  private show(start: 'first' | 'last'): void {
    if (this.open() || !this.popover.open()) {
      return;
    }

    if (start === 'last') {
      this.nav.last();
    } else {
      this.nav.first();
    }
    // The menu is drawn in a moment, in the overlay container.
    afterNextRender(() => this.focusActive(), { injector: this.injector });
  }

  private focusActive(): void {
    const items = this.popover.panelElement?.querySelectorAll<HTMLElement>('[role="menuitem"]');
    items?.item(this.nav.activeIndex())?.focus();
  }
}
