import { Directionality } from '@angular/cdk/bidi';
import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectorRef,
  Component,
  ElementRef,
  afterRenderEffect,
  booleanAttribute,
  computed,
  contentChildren,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
  viewChild,
  viewChildren,
} from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { radioTarget } from '../../forms/control/radio-keys';
import { ModalSizing } from '../../modal/modal-sizing';
import { UI_TEXT } from '../../ui-text';
import { Tab, TabContent } from './tab';
import { tabMove, type TabsOrientation } from './tab-keys';

let nextId = 0;

/** How tall a group of tabs is: as its tallest panel, whichever is shown, or as the panel that is shown. */
export type TabsHeight = 'tallest' | 'shown';

/**
 * A row of tabs over the panels they choose between: the WAI-ARIA tabs pattern.
 *
 * ```html
 * <erp-tabs label="Record sections" [(selected)]="tabId">
 *   <erp-tab id="profile" label="Profile">
 *     <ng-template erpTabContent> ... </ng-template>
 *   </erp-tab>
 *   <erp-tab id="access" label="Access" [badge]="3" [disabled]="!saved" (firstShown)="loadAccess()">
 *     <ng-template erpTabContent> ... </ng-template>
 *   </erp-tab>
 * </erp-tabs>
 * ```
 *
 * - **What is shown.** One tab is selected at a time: the one `selected` names, or the first that is not disabled. `selected` is two-way,
 *   so a feature can keep it in the address (`?tab=access`) and the tabs do nothing about routing. An id that no tab has (yet) shows the
 *   first tab without changing what `selected` holds, so a tab that arrives later is shown when it does; a `null` is filled in with the
 *   tab that is shown.
 * - **Keyboard.** The row is one stop in the tab order: the selected tab. Left and Right (Up and Down when `orientation` is `vertical`)
 *   go to the next and the previous tab, round the ends, and the tab they go to is shown (automatic activation); Home and End go to the
 *   first and the last; a tab that is disabled is passed over. The Tab key leaves the row.
 * - **A row that is too wide** scrolls, and shows a button at the end that has more to show. The keyboard needs no button: the arrows take
 *   the focus to a tab that is out of sight and the row brings it into view. A tab that `selected` chooses is brought into view too.
 * - **Panels.** A panel is created when its tab is first selected and kept from then on, so that a form's state survives a switch;
 *   `eager` creates them all at once. Hidden panels are inert and are not read out. They all share one grid cell, so the group is as tall
 *   as its tallest panel (of those that exist) and switching tabs does not move what is below it, which a record modal, whose size is
 *   worked out from its content, depends on. With `eager` the height is known from the start; without it, it can grow the first time a
 *   taller tab is shown.
 * - **`height="shown"`** makes the group as tall as the panel that is shown instead, for a window that fills the screen (its size does not
 *   depend on what is in it) and whose tabs are of very different lengths: under a short one the rest would be empty room to scroll through.
 * - **A field that is wrong** in a tab that is not shown gets its tab selected when Save moves the focus to it (`focusFirstInvalid`).
 *   The panel has to exist to be found, so a form with required fields in its tabs uses `eager`.
 * - **In a modal** it asks for an extra large one (docs/adr/0015: a tab group is `xl`), unless the modal was opened with a size of its own.
 *   It works the same outside one.
 */
@Component({
  selector: 'erp-tabs',
  imports: [NgTemplateOutlet, Icon],
  templateUrl: './tabs.html',
  styleUrl: './tabs.scss',
  host: { '(erp-reveal)': 'onReveal($event)' },
})
export class Tabs {
  private readonly direction = inject(Directionality);
  private readonly changes = inject(ChangeDetectorRef);
  protected readonly text = inject(UI_TEXT);
  private readonly uid = `erp-tabs-${nextId++}`;

  /** The accessible name of the row of tabs: what they are tabs of ("Record sections"). */
  readonly label = input.required<string>();
  /** The `id` of the tab that is shown. Two-way. */
  readonly selected = model<string | null>(null);
  readonly orientation = input<TabsOrientation>('horizontal');
  /** Creates every panel at once, instead of when its tab is first shown. */
  readonly eager = input(false, { transform: booleanAttribute });
  /** As tall as the tallest panel, so that switching moves nothing; or as the one that is shown (see above). */
  readonly height = input<TabsHeight>('tallest');

  protected readonly tabs = contentChildren(Tab);

  private readonly list = viewChild<ElementRef<HTMLElement>>('list');
  private readonly buttons = viewChildren<ElementRef<HTMLButtonElement>>('item');
  private readonly panels = viewChildren<ElementRef<HTMLElement>>('panel');

  /** The tab that is shown: the one asked for, if it is there and can be shown, else the first that can be. */
  protected readonly current = computed(() => {
    const wanted = this.selected();
    const tabs = this.tabs();
    return tabs.find((tab) => tab.id() === wanted && !tab.disabled()) ?? tabs.find((tab) => !tab.disabled()) ?? null;
  });
  private readonly usable = computed(() => this.tabs().map((tab) => !tab.disabled()));

  /** Whether the row has more to show before and after what is in view. */
  protected readonly moreBefore = signal(false);
  protected readonly moreAfter = signal(false);

  constructor() {
    // A tab group in a modal needs an extra large one, whatever it holds: a field in a panel that has not been created yet cannot say so.
    const sizing = inject(ModalSizing, { optional: true });
    effect((onCleanup) => {
      if (sizing) {
        onCleanup(sizing.requireAtLeast('xl'));
      }
    });

    // Once the page has been drawn, not before: a tab that is made in the same pass as its group has not had its inputs set until then.
    afterRenderEffect({
      write: () => {
        const tab = this.current();
        // The tab that is shown is the one that has been shown, from now on; and the first time, the tab says so.
        untracked(() => tab?.markShown());
        // Nothing was chosen: what is shown is the choice, which the application, holding it two ways, is told.
        if (tab !== null && this.selected() === null) {
          untracked(() => this.selected.set(tab.id()));
        }
      },
    });

    // The tab that is shown is in view, however the row is scrolled; and how much more there is to scroll to is read again.
    afterRenderEffect({
      mixedReadWrite: () => {
        const index = this.tabs().indexOf(this.current() as Tab);
        const item = this.buttons()[index]?.nativeElement;
        if (item !== undefined) {
          this.reveal(item);
        }
      },
      read: () => {
        this.tabs();
        this.orientation();
        this.measure();
      },
    });

    // The room, or the tabs, changed size: a longer label, a badge that grew, a window that was resized.
    effect((onCleanup) => {
      const list = this.list()?.nativeElement;
      if (list === undefined || typeof ResizeObserver === 'undefined') {
        return;
      }

      const observer = new ResizeObserver(() => this.measure());
      observer.observe(list);
      this.buttons().forEach((button) => observer.observe(button.nativeElement));
      onCleanup(() => observer.disconnect());
    });
  }

  // --- what the template calls ----------------------------------------------------------------------------------------------

  protected tabId(tab: Tab): string {
    return `${this.uid}-tab-${tab.id()}`;
  }

  protected panelId(tab: Tab): string {
    return `${this.uid}-panel-${tab.id()}`;
  }

  /** The panel of a tab exists once the tab has been shown, or from the start with `eager`; the one in view always does. */
  protected exists(tab: Tab): boolean {
    return this.eager() || tab.visited() || tab === this.current();
  }

  protected hasBadge(tab: Tab): boolean {
    const badge = tab.badge();
    return badge !== undefined && badge !== '';
  }

  protected select(tab: Tab): void {
    if (!tab.disabled()) {
      this.selected.set(tab.id());
    }
  }

  /** Something in a panel is about to be given the focus (see `focusFirstInvalid`): its tab is selected first. */
  protected onReveal(event: Event): void {
    const tab = this.tabs()[this.panels().findIndex((panel) => panel.nativeElement.contains(event.target as Node))];
    if (tab !== undefined && tab !== this.current() && !tab.disabled()) {
      this.selected.set(tab.id());
      // Now, not at the next turn: the focus moves as soon as this returns, and a panel that is still inert refuses it.
      this.changes.detectChanges();
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    const move = tabMove(event.key, this.orientation(), this.direction.value === 'rtl');
    const from = this.buttons().findIndex((button) => button.nativeElement === event.target);
    if (move === null || from === -1 || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
      return;
    }

    event.preventDefault();
    const target = radioTarget(this.usable(), from, move);
    if (target !== null) {
      this.select(this.tabs()[target]);
      this.buttons()[target].nativeElement.focus();
    }
  }

  /** The buttons at the ends of a row that is wider than its room: a way for the pointer to bring the rest into view. */
  protected scrollBy(direction: 1 | -1): void {
    const list = this.list()?.nativeElement;
    if (list === undefined) {
      return;
    }

    const rtl = this.direction.value === 'rtl' ? -1 : 1;
    const behavior = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
    list.scrollBy?.({ left: direction * rtl * list.clientWidth * 0.8, behavior });
  }

  protected measure(): void {
    const list = this.list()?.nativeElement;
    if (list === undefined) {
      return;
    }

    // `scrollLeft` is negative in a row that is written right to left, so the distance is what is compared.
    const scrolled = Math.abs(list.scrollLeft);
    this.moreBefore.set(this.orientation() === 'horizontal' && scrolled > 1);
    this.moreAfter.set(this.orientation() === 'horizontal' && scrolled + list.clientWidth < list.scrollWidth - 1);
  }

  /** Scrolls the row, and nothing else, just far enough for the tab to be in it. */
  private reveal(item: HTMLElement): void {
    const list = this.list()?.nativeElement;
    if (list === undefined) {
      return;
    }

    const room = list.getBoundingClientRect();
    const box = item.getBoundingClientRect();
    if (this.orientation() === 'vertical') {
      list.scrollTop += box.top < room.top ? box.top - room.top : box.bottom > room.bottom ? box.bottom - room.bottom : 0;
    } else {
      list.scrollLeft += box.left < room.left ? box.left - room.left : box.right > room.right ? box.right - room.right : 0;
    }
  }
}

/** Everything a template needs to write tabs: `imports: [TABS]`. */
export const TABS = [Tabs, Tab, TabContent] as const;
