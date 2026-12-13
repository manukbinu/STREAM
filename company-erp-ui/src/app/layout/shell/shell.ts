import { DOCUMENT, NgOptimizedImage } from '@angular/common';
import { Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService, BrandingService, NavigationService, WorkingContextStore, type ContextLevel } from '@erp/core';
import { ThemeService, type ThemeMode } from '@erp/theme';
import {
  Alert,
  Avatar,
  Breadcrumb,
  Button,
  Icon,
  IconButton,
  MenuButton,
  NavMenu,
  NotificationService,
  SegmentedControl,
  Skeleton,
  type BreadcrumbItem,
  type MenuItem,
  type NavNode,
  type SegmentedOption,
} from '@erp/ui';
import { AppearanceSync } from '../appearance/appearance-sync';
import { ContextBar } from '../context-bar/context-bar';
import { ContextCoordinator } from '../context-bar/context-coordinator';
import { InboxMenu } from '../inbox/inbox-menu';
import { toNavNodes } from './nav-nodes';

/** Below this width the menu is a drawer that opens over the page, and the working context takes a row of its own. The phone layout wins over the sidebar options. */
const COMPACT_QUERY = '(max-width: 64rem)';

const THEME_OPTIONS: readonly SegmentedOption<ThemeMode>[] = [
  { value: 'light', label: 'Light', icon: 'sun' },
  { value: 'dark', label: 'Dark', icon: 'moon' },
  { value: 'system', label: 'Match my device', icon: 'monitor' },
];

const USER_MENU: readonly MenuItem[] = [{ id: 'change-password', label: 'Change password', icon: 'key-round' }];

const pathOf = (url: string): string => url.split(/[?#]/, 1)[0];

/**
 * The application around every signed-in page: a glass sidebar with the main menu (modules, then Settings, then Logout, always last), a
 * glass top bar with where you are, the working context, the theme switch, the notification bell and the account menu, and the page itself. Below tablet width
 * the sidebar becomes a drawer.
 *
 * The person's Settings shape it (they are read from the theme engine, as signals; the shell never reads storage):
 *  - the sidebar is `expanded` beside the page, `collapsed` to a rail of icons (tooltips, a flyout for a menu of pages), or `overlay`: hidden until
 *    it is opened, as on a phone, on any width. It is at the `start` or the `end` of the window (the left or the right, mirrored in a language that
 *    reads right to left), and glass or solid;
 *  - the top bar is glass or solid, compact, default or tall, and `fixed` in view or `scrolling` away with the page.
 * Below the compact breakpoint the phone layout wins: the sidebar is the drawer from the start, whatever the setting.
 *
 * It holds no business logic: the menu comes from the server (`NavigationService`), the context from `WorkingContextStore`, and a menu
 * entry that is pressed is the router's business.
 */
@Component({
  selector: 'erp-shell',
  imports: [FormsModule, NgOptimizedImage, RouterOutlet, Alert, Avatar, Breadcrumb, Button, ContextBar, Icon, IconButton, InboxMenu, MenuButton, NavMenu, SegmentedControl, Skeleton],
  templateUrl: './shell.html',
  styleUrls: ['./shell.scss', './shell-sidebar.scss'],
  host: { '(keydown.escape)': 'closeDrawer()' },
})
export class Shell {
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly notifications = inject(NotificationService);
  private readonly appearance = inject(AppearanceSync);
  protected readonly auth = inject(AuthService);
  protected readonly branding = inject(BrandingService);
  protected readonly navigation = inject(NavigationService);
  protected readonly context = inject(WorkingContextStore);
  protected readonly contextCoordinator = inject(ContextCoordinator);
  protected readonly theme = inject(ThemeService);

  protected readonly themeOptions = THEME_OPTIONS;
  protected readonly userMenu = USER_MENU;

  /** Where the router is, as of the last finished navigation. */
  protected readonly currentUrl = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  protected readonly nodes = computed<readonly NavNode[]>(() => toNavNodes(this.navigation.modules()));
  private readonly trail = computed(() => this.navigation.trail(this.currentUrl()));
  protected readonly breadcrumb = computed<readonly BreadcrumbItem[]>(() =>
    this.trail().map((entry) => (entry.route === null ? { label: entry.name } : { label: entry.name, route: entry.route })),
  );
  /** Said when focus moves to the page after navigating, so a screen reader hears where it is. */
  protected readonly pageName = computed(() => this.trail().at(-1)?.name ?? null);

  /** The organization has set the colour theme for everybody: the quick switch is shown switched off. */
  protected readonly modeLocked = computed(() => this.appearance.isLocked('appearance.mode'));

  protected readonly userName = computed(() => this.auth.user()?.displayName ?? '');
  protected readonly userDetail = computed(() => this.auth.user()?.email ?? this.auth.user()?.username ?? '');

  protected readonly compact = signal(false);
  /** What the person chose for the top bar and the sidebar. */
  protected readonly navbar = this.theme.navbar;
  protected readonly sidebar = this.theme.sidebar;
  /** How the sidebar is drawn: beside the page, as a rail of icons, or as a drawer (on a phone, or because the person chose to have it hidden until opened). */
  protected readonly layout = computed<'expanded' | 'rail' | 'drawer'>(() => {
    const state = this.sidebar().state;
    return this.compact() || state === 'overlay' ? 'drawer' : state === 'collapsed' ? 'rail' : 'expanded';
  });
  /** Which edge of the window the sidebar is at: the start, always, on a phone. */
  protected readonly side = computed(() => (this.compact() ? 'start' : this.sidebar().position));
  private readonly drawerOpen = signal(false);
  /** The drawer is showing over the page: the rest of the page is out of reach until it is closed. */
  protected readonly drawerActive = computed(() => this.layout() === 'drawer' && this.drawerOpen());

  private readonly navMenu = viewChild.required(NavMenu);
  // `#toggle` is on a component, so without `read` the query would answer with the component and not its element.
  private readonly toggle = viewChild.required<unknown, ElementRef<HTMLElement>>('toggle', { read: ElementRef });
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');

  private lastPath: string | null = null;

  constructor() {
    const query = this.document.defaultView?.matchMedia?.(COMPACT_QUERY);
    if (query) {
      this.compact.set(query.matches);
      const onChange = (event: MediaQueryListEvent) => this.compact.set(event.matches);
      query.addEventListener('change', onChange);
      inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
    }

    // The sidebar stopping being a drawer (the window was widened, or the person put it beside the page) closes a drawer that was open, so it cannot
    // linger and make the page unreachable.
    effect(() => {
      if (this.layout() !== 'drawer') {
        untracked(() => this.drawerOpen.set(false));
      }
    });

    // Going to another page (not just opening a record over this one) closes the drawer, and moves focus to the page: a screen reader
    // would otherwise stay on the link that was pressed, in a menu that is going away.
    effect(() => {
      const path = pathOf(this.currentUrl());
      untracked(() => {
        if (this.lastPath !== null && path !== this.lastPath) {
          this.drawerOpen.set(false);
          afterNextRender(() => this.main().nativeElement.focus({ preventScroll: true }), { injector: this.injector });
        }
        this.lastPath = path;
      });
    });
  }

  protected openDrawer(): void {
    this.drawerOpen.set(true);
    // The menu keeps one place for the keyboard (the current page, or the last entry used): that is where the person is taken.
    afterNextRender(() => this.navMenu().focus(), { injector: this.injector });
  }

  protected closeDrawer(): void {
    if (this.drawerActive()) {
      this.drawerOpen.set(false);
      afterNextRender(() => this.toggle().nativeElement.querySelector<HTMLElement>('button')?.focus(), { injector: this.injector });
    }
  }

  /** The skip link: a plain `#anchor` would be resolved against the base URL and reload the application. */
  protected skipToContent(event: Event): void {
    event.preventDefault();
    this.main().nativeElement.focus();
  }

  protected onMenuAction(node: NavNode): void {
    if (node.id === 'logout') {
      void this.auth.signOut();
    }
  }

  protected onUserMenu(id: string): void {
    if (id === 'change-password') {
      void this.router.navigate(['/change-password'], { queryParams: { returnUrl: this.router.url } });
    }
  }

  /**
   * The quick switch in the top bar keeps the choice, like the Settings screen does; the whole appearance is saved with it. A mode in which the
   * person's own colours cannot be read is not applied (the engine's contrast guard): they are told, and the switch stays where it was.
   */
  protected async setThemeMode(mode: ThemeMode): Promise<void> {
    const before = this.theme.mode();
    this.theme.setMode(mode);
    if (!this.theme.canSave()) {
      this.theme.setMode(before);
      this.notifications.warning('Your colours cannot be read in that theme, so it was not applied. Change them in Settings, then Theme.');
      return;
    }

    const result = await this.appearance.save();
    if (!result.ok) {
      this.notifications.error('Your theme could not be saved. It will go back when you sign in again.');
    }
  }

  protected async chooseContext(selection: { readonly level: ContextLevel; readonly id: number }): Promise<void> {
    const result = await this.context.select(selection.level, selection.id);
    if (!result.ok) {
      this.notifications.error(result.error.message);
    }
  }
}
