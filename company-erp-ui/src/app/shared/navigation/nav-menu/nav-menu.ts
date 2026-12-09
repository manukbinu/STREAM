import { NgTemplateOutlet } from '@angular/common';
import { Component, ElementRef, afterRenderEffect, computed, inject, input, linkedSignal, output, signal, viewChild } from '@angular/core';
import { Router, RouterLink, containsTree, type IsActiveMatchOptions, type UrlTree } from '@angular/router';
import { Icon } from '../../components/icon/icon';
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
 *  - a `module` is a heading with its children below it; a `section` is a smaller heading;
 *  - a `menu` with a `route` is a link; one without a route opens a list of its `page`s (a button with `aria-expanded`, open when one
 *    of its pages is the current one); a `page` is an indented link;
 *  - the current page is the link whose path is the URL's path (the query string is ignored); it has `aria-current="page"`;
 *  - an `action` is a button. The ones that end the list are pinned below the scrolling area, so they stay in view; `(action)` says
 *    which was pressed. `(navigated)` says a link was followed (the shell closes its drawer on it).
 *
 * Keyboard: the menu is one stop in the Tab order (the current page, or the last item used); ArrowUp and ArrowDown move between the
 * items on screen, Home and End to the first and last, ArrowRight opens and ArrowLeft closes a list (and leaves it for the expander
 * above). Tab leaves the menu; focus is never trapped.
 *
 * `currentRoute` replaces the router's URL as the current page. Leave it out in the application; it is for the UI kit and for tests.
 */
@Component({
  selector: 'erp-nav-menu',
  imports: [Icon, NgTemplateOutlet, RouterLink],
  templateUrl: './nav-menu.html',
  styleUrl: './nav-menu.scss',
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

  /** A link was followed (not when it was opened in another tab). */
  readonly navigated = output<NavNode>();
  /** An `action` node was pressed. */
  readonly action = output<NavNode>();

  protected readonly name = computed(() => this.label() ?? this.text.mainMenu);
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
   * The expanders that are open. A person opens and closes them; and whenever the current page changes, the ones it is in are opened
   * as well (what was open stays), so the current page is never hidden by the menu itself.
   */
  protected readonly open = linkedSignal<readonly string[], ReadonlySet<string>>({
    source: () => this.currentEntry()?.expanders ?? NOTHING_OPEN,
    computation: (expanders, previous) => new Set([...(previous?.value ?? []), ...expanders]),
  });

  private readonly order = computed(() => focusableEntries([...this.tree().body, ...this.tree().pinned], this.open()));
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

  /** A closed menu that holds the current page says so, so a person who closes it does not lose where they are. */
  protected holdsCurrent(entry: NavEntry): boolean {
    return !this.open().has(entry.key) && (this.currentEntry()?.expanders.includes(entry.key) ?? false);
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
    const isOpen = entry.type === 'expander' && this.open().has(entry.key);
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
        if (entry.type !== 'expander') {
          return;
        }
        if (isOpen) {
          target = order[index + 1]; // its first page
        } else {
          this.setOpen(entry, true);
        }
        break;
      case 'ArrowLeft': {
        if (isOpen) {
          this.setOpen(entry, false);
        } else {
          const above = entry.expanders[entry.expanders.length - 1];
          if (above === undefined) {
            return;
          }
          target = order.find((candidate) => candidate.key === above);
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
