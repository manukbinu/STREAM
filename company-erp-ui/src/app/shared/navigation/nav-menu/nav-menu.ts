import { NgTemplateOutlet } from '@angular/common';
import { Component, ElementRef, afterRenderEffect, booleanAttribute, computed, effect, inject, input, linkedSignal, output, signal, untracked, viewChild } from '@angular/core';
import { Router, RouterLink, containsTree, type IsActiveMatchOptions, type UrlTree } from '@angular/router';
import { Icon } from '../../components/icon/icon';
import { Popover, type PopoverPlacement } from '../../overlays/popover/popover';
import { Tooltip, type TooltipPlacement } from '../../overlays/tooltip/tooltip';
import { UI_TEXT } from '../../ui-text';
import { ABSOLUTE_LINKS } from '../absolute-links';
import { buildNavTree, focusableEntries, linkEntries, type NavEntry, type NavNode } from './nav-model';

/** A link is the current page when its path is the path of the URL, whatever the query string says: records open as modals over their list (`?view=`). */
const CURRENT_PAGE: Partial<IsActiveMatchOptions> = { paths: 'exact', queryParams: 'ignored', matrixParams: 'ignored', fragment: 'ignored' };

const NOTHING_OPEN: readonly string[] = [];

let nextMenuId = 0;

/**
 * The main menu: the modules, sections, menus and pages a person may open, and the actions that end it (Logout).
 *
 * It draws what it is given and nothing else. The application builds the nodes (from the server's menu, with Logout appended), and the
 * glass sidebar the menu sits in is the shell's: this fills the height its parent gives it and scrolls inside.
 *
 *  - a `module` is a heading with its children below it, and a button: it opens and closes them, and starts open;
 *  - a `section` opens a list of its menus, and a `menu` without a `route` opens a list of its `page`s: each is a button with `aria-expanded`,
 *    open when the current page is inside it (and the person may open and close it; what they opened stays open). A section the client has not
 *    defined yet says "to be defined" when it is opened (`NavNode.placeholder`). A `menu` with a `route` is a link; a `page` is an indented link;
 *  - the current page is the link whose path is the URL's path (the query string is ignored); it has `aria-current="page"`;
 *  - an `action` is a button. The ones that end the list are pinned below the scrolling area, so they stay in view; `(action)` says
 *    which was pressed. `(navigated)` says a link was followed (the shell closes its drawer on it).
 *
 * Keyboard: the menu is one stop in the Tab order (the current page, or the last item used); ArrowUp and ArrowDown move between the
 * items on screen, Home and End to the first and last, ArrowRight opens and ArrowLeft closes a list (and leaves it for the expander
 * above). Tab leaves the menu; focus is never trapped.
 *
 * `rail` draws the menu as a rail of icons, for a sidebar that is collapsed (Settings, Sidebar): an entry is its icon, which a tooltip names (and which a
 * screen reader reads by its name, as before), the modules are not buttons but headings that are not shown and still name their groups (what is in a module
 * is always shown), and a section or a menu that opens a list opens it as a flyout beside the rail instead of under the entry. The keyboard is the same: one Tab stop, the arrows between the icons, and Right (or Enter) opens
 * a flyout, in which Up and Down walk the pages, Escape closes it and gives the focus back to its icon. `railSide` says which edge of the window the rail is
 * on (`end` for a sidebar on the right), so the tooltips and the flyouts open towards the page.
 *
 * `currentRoute` replaces the router's URL as the current page. Leave it out in the application; it is for the UI kit and for tests.
 */
@Component({
  selector: 'erp-nav-menu',
  imports: [Icon, NgTemplateOutlet, Popover, RouterLink, Tooltip],
  templateUrl: './nav-menu.html',
  styleUrls: ['./nav-menu.scss', './nav-rail.scss'],
  providers: [ABSOLUTE_LINKS],
  // One listener each for the whole menu, not one per row: the keys and the focus of every row arrive here as they bubble.
  host: { '(focusin)': 'onFocusIn($event)', '(keydown)': 'onKeydown($event)' },
})
export class NavMenu {
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly text = inject(UI_TEXT);
  private readonly domPrefix = `erp-nav-${nextMenuId++}`;

  readonly nodes = input.required<readonly NavNode[]>();
  /** The accessible name of the landmark. Default: "Main menu". Two menus on one page need two names. */
  readonly label = input<string | undefined>(undefined);
  /** The route to treat as the current page. `undefined` (the default) follows the router; `null` says there is none. */
  readonly currentRoute = input<string | null | undefined>(undefined);
  /** Draws the menu as a rail of icons (a collapsed sidebar). */
  readonly rail = input(false, { transform: booleanAttribute });
  /** The edge of the window a rail is on: its tooltips and flyouts open the other way. */
  readonly railSide = input<'start' | 'end'>('start');

  /** A link was followed (not when it was opened in another tab). */
  readonly navigated = output<NavNode>();
  /** An `action` node was pressed. */
  readonly action = output<NavNode>();

  protected readonly name = computed(() => this.label() ?? this.text.mainMenu);
  protected readonly tooltipPlacement = computed<TooltipPlacement>(() => (this.railSide() === 'end' ? 'start' : 'end'));
  protected readonly flyoutPlacement = computed<PopoverPlacement>(() => (this.railSide() === 'end' ? 'start-start' : 'end-start'));
  /** The menu whose flyout is open, by its key: one at a time. */
  protected readonly flyout = signal<string | null>(null);
  protected readonly tree = computed(() => buildNavTree(this.nodes(), (route) => this.router.parseUrl(route), this.domPrefix));

  private readonly scroller = viewChild.required<ElementRef<HTMLElement>>('scroller');

  private readonly currentUrl = computed<UrlTree | null>(() => {
    const route = this.currentRoute();
    if (route === undefined) {
      return this.router.lastSuccessfulNavigation()?.finalUrl ?? null;
    }
    return route === null ? null : this.router.parseUrl(route);
  });

  private readonly links = computed(() => linkEntries([...this.tree().body, ...this.tree().pinned]));
  private readonly currentEntry = computed(() => this.links().find((entry) => this.isCurrent(entry)) ?? null);

  /**
   * The modules and expanders that are open. A person opens and closes them; and whenever the current page changes, the ones it is in are opened
   * as well (what was open stays), so the current page is never hidden by the menu itself. A module starts open, when the menu first has it.
   */
  protected readonly open = linkedSignal<{ readonly current: readonly string[]; readonly modules: readonly string[] }, ReadonlySet<string>>({
    source: () => ({ current: this.currentEntry()?.expanders ?? NOTHING_OPEN, modules: this.tree().openByDefault }),
    computation: (source, previous) => {
      const known = new Set(previous?.source.modules);
      return new Set([...(previous?.value ?? []), ...source.current, ...source.modules.filter((key) => !known.has(key))]);
    },
  });

  // In a rail what a section or a menu holds is in its flyout, which is not part of the menu's own walk: only the icons are.
  private readonly order = computed(() => focusableEntries([...this.tree().body, ...this.tree().pinned], this.open(), this.rail()));
  private readonly focusedKey = signal<string | null>(null);

  /**
   * The one item in the Tab order: the one last used, if it is still on screen; else the current page; else the first item. Always
   * something that is there, so the menu can always be entered.
   */
  protected readonly tabStop = computed(() => {
    const order = this.order();
    const onScreen = (key: string | null | undefined): key is string => key != null && order.some((entry) => entry.key === key);
    const focused = this.focusedKey();
    const current = this.currentEntry()?.key;
    return onScreen(focused) ? focused : onScreen(current) ? current : (order[0]?.key ?? null);
  });

  constructor() {
    // A flyout belongs to a rail: when the menu is a list again there is nothing for it to open from.
    effect(() => {
      if (!this.rail()) {
        untracked(() => this.flyout.set(null));
      }
    });

    // A long menu keeps the current page in view when it is opened and when the route changes, by scrolling the menu's own area.
    afterRenderEffect(() => {
      const current = this.currentEntry();
      if (current !== null) {
        this.reveal(current.key);
      }
    });
  }

  protected isCurrent(entry: NavEntry): boolean {
    const url = this.currentUrl();
    return url !== null && entry.url !== null && containsTree(url, entry.url, CURRENT_PAGE);
  }

  /** Moves focus into the menu, to its one stop in the Tab order. For the shell, when it opens the menu as a drawer. */
  focus(): void {
    const key = this.tabStop();
    if (key !== null) {
      this.itemFor(key)?.focus();
    }
  }

  /** A closed menu that holds the current page says so, so a person who closes it does not lose where they are. (A rail's menu is never open: its pages are in a flyout.) */
  protected holdsCurrent(entry: NavEntry): boolean {
    return (this.rail() || !this.open().has(entry.key)) && (this.currentEntry()?.expanders.includes(entry.key) ?? false);
  }

  /** What the tooltip of a row says: the row's name, in a rail, where the name is not otherwise to be seen. */
  protected tip(entry: NavEntry): string {
    return this.rail() ? entry.node.label : '';
  }

  /** Every page of a menu, for its flyout. */
  protected flyoutLinks(entry: NavEntry): readonly NavEntry[] {
    return linkEntries(entry.children);
  }

  protected toggleFlyout(entry: NavEntry): void {
    this.flyout.update((open) => (open === entry.key ? null : entry.key));
  }

  /** The flyout was closed by the panel itself (Escape, a click elsewhere): the menu follows. */
  protected onFlyoutChange(entry: NavEntry, open: boolean): void {
    this.flyout.update((current) => (open ? entry.key : current === entry.key ? null : current));
  }

  /** A page was chosen in a flyout: it is followed like any link of the menu, and the flyout goes. */
  protected onFlyoutLink(event: MouseEvent, entry: NavEntry, popover: Popover): void {
    this.onLinkClick(event, entry);
    popover.hide();
  }

  /** Up and Down walk the pages of a flyout, Home and End go to its ends. Tab and Escape are the panel's. */
  protected onFlyoutKeydown(event: KeyboardEvent): void {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
      return;
    }

    const links = [...(event.currentTarget as HTMLElement).querySelectorAll<HTMLElement>('a')];
    const index = links.indexOf(event.target as HTMLElement);
    let target: HTMLElement | undefined;
    switch (event.key) {
      case 'ArrowDown':
        target = links[index + 1] ?? links[0];
        break;
      case 'ArrowUp':
        target = links[index - 1] ?? links[links.length - 1];
        break;
      case 'Home':
        target = links[0];
        break;
      case 'End':
        target = links[links.length - 1];
        break;
    }

    if (target !== undefined && index !== -1) {
      event.preventDefault();
      target.focus();
    }
  }

  protected toggle(entry: NavEntry): void {
    this.setOpen(entry, !this.open().has(entry.key));
  }

  protected onLinkClick(event: MouseEvent, entry: NavEntry): void {
    this.focusedKey.set(entry.key);
    // A click that opens the link elsewhere (a new tab, a new window) does not leave this page, so it is not "following" it.
    if (event.button === 0 && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey) {
      this.navigated.emit(entry.node);
    }
  }

  protected onAction(entry: NavEntry): void {
    this.focusedKey.set(entry.key);
    this.action.emit(entry.node);
  }

  protected onFocusIn(event: FocusEvent): void {
    const key = this.keyOf(event.target);
    if (key !== null) {
      this.focusedKey.set(key);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
      return;
    }

    const order = this.order();
    const index = order.findIndex((entry) => entry.key === this.keyOf(event.target));
    if (index < 0) {
      return;
    }

    const entry = order[index];
    const opens = entry.type === 'expander' || entry.type === 'module';
    const isOpen = opens && this.open().has(entry.key);
    let target: NavEntry | undefined;

    switch (event.key) {
      case 'ArrowDown':
        target = order[index + 1];
        break;
      case 'ArrowUp':
        target = order[index - 1];
        break;
      case 'Home':
        target = order[0];
        break;
      case 'End':
        target = order[order.length - 1];
        break;
      case 'ArrowRight':
        if (!opens) {
          return;
        }
        if (this.rail()) {
          // The pages of a menu are in its flyout, which takes the focus when it opens.
          this.flyout.set(entry.key);
        } else if (isOpen) {
          // Its first entry, when it has one (a section that is "to be defined" has none: the next row is not inside it).
          const first = order[index + 1];
          target = first?.expanders.includes(entry.key) ? first : undefined;
        } else {
          this.setOpen(entry, true);
        }
        break;
      case 'ArrowLeft': {
        if (isOpen) {
          this.setOpen(entry, false);
        } else {
          // What it is inside, when that can be reached (in a rail the modules are not there, and nothing is above an icon).
          target = order.find((candidate) => candidate.key === entry.expanders[entry.expanders.length - 1]);
          if (target === undefined) {
            return;
          }
        }
        break;
      }
      default:
        return;
    }

    event.preventDefault();
    if (target !== undefined) {
      this.itemFor(target.key)?.focus();
    }
  }

  private setOpen(entry: NavEntry, open: boolean): void {
    this.open.update((current) => {
      const next = new Set(current);
      if (open) {
        next.add(entry.key);
      } else {
        next.delete(entry.key);
      }
      return next;
    });
  }

  private keyOf(target: EventTarget | null): string | null {
    return (target as Element | null)?.closest<HTMLElement>('[data-nav-key]')?.dataset['navKey'] ?? null;
  }

  private itemFor(key: string): HTMLElement | undefined {
    return [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-nav-key]')].find((item) => item.dataset['navKey'] === key);
  }

  /** Scrolls the menu's own area, and nothing else, just far enough for the item to be in it. */
  private reveal(key: string): void {
    const item = this.itemFor(key);
    if (item === undefined) {
      return;
    }

    const scroller = this.scroller().nativeElement;
    const area = scroller.getBoundingClientRect();
    const box = item.getBoundingClientRect();
    if (box.top < area.top) {
      scroller.scrollTop -= area.top - box.top;
    } else if (box.bottom > area.bottom) {
      scroller.scrollTop += box.bottom - area.bottom;
    }
  }
}
