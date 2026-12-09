import { Component, DestroyRef, ElementRef, afterNextRender, inject, signal } from '@angular/core';
import { Breadcrumb, Button, Card, NavMenu, type BreadcrumbItem, type NavNode } from '@erp/ui';

const node = (id: string, label: string, kind: NavNode['kind'], extra: Partial<NavNode> = {}): NavNode => ({ id, label, kind, ...extra });

/** What the shell draws for a person who may see Administration and Settings: the server's menu, then Logout, which the application adds. */
const MENU: readonly NavNode[] = [
  node('administration', 'Administration', 'module', {
    icon: 'building-2',
    children: [
      node('basic', 'Basic', 'section', {
        children: [
          node('companies', 'Companies', 'menu', { icon: 'building', route: '/administration/companies' }),
          node('branches', 'Branches', 'menu', { icon: 'map-pin', route: '/administration/branches' }),
          node('users', 'Users', 'menu', {
            icon: 'users',
            children: [
              node('user', 'User', 'page', { route: '/administration/users' }),
              node('access', 'User access', 'page', { route: '/administration/users/access' }),
            ],
          }),
        ],
      }),
      node('activity', 'Activity', 'section', {
        children: [node('log', 'Activity Log', 'menu', { icon: 'history', route: '/administration/activity-log' })],
      }),
    ],
  }),
  node('settings', 'Settings', 'module', {
    icon: 'settings',
    children: [
      node('theme', 'Theme', 'menu', { icon: 'palette', route: '/settings/theme' }),
      node('typography', 'Typography', 'menu', { icon: 'type', route: '/settings/typography' }),
    ],
  }),
  node('logout', 'Logout', 'action', { icon: 'log-out' }),
];

/** Entries the library cannot draw as the server described them: an icon it has not got, none at all, and a menu that is only a heading. */
const AWKWARD: readonly NavNode[] = [
  node('awkward', 'From the server', 'module', {
    children: [
      node('unknown', 'An icon this build lacks', 'menu', { icon: 'a-newer-icon', route: '/awkward/unknown' }),
      node('none', 'No icon at all', 'menu', { route: '/awkward/none' }),
      node('known', 'An icon it has', 'menu', { icon: 'layers', route: '/awkward/known' }),
      node('long', 'An entry whose label is a great deal longer than the width of the menu can hold on one line', 'menu', {
        icon: 'file-question',
        route: '/awkward/long',
      }),
    ],
  }),
];

interface Place {
  readonly label: string;
  readonly route: string | null;
}

const PLACES: readonly Place[] = [
  { label: 'Companies', route: '/administration/companies' },
  { label: 'User access', route: '/administration/users/access' },
  { label: 'Activity Log', route: '/administration/activity-log' },
  { label: 'Typography', route: '/settings/typography' },
  { label: 'No page', route: null },
];

/**
 * The UI kit's "navigation" cards: every component of the shared library's navigation group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 *
 * The menu's links go to pages that are not built yet, and the kit is not the place to leave by clicking one. So a click on a link in
 * here is stopped on its way down and the demonstration moves its "current page" instead, which also shows the menu following it.
 */
@Component({
  selector: 'erp-kit-navigation',
  imports: [Breadcrumb, Button, Card, NavMenu],
  templateUrl: './navigation-section.html',
  styleUrl: './navigation-section.scss',
})
export class KitNavigationSection {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly menu = MENU;
  protected readonly awkward = AWKWARD;
  protected readonly places = PLACES;

  /** The page the menus show as current: the one the demonstration is on. */
  protected readonly current = signal<string | null>('/administration/users/access');
  /** What the menus last reported. */
  protected readonly lastEvent = signal('Nothing pressed yet.');

  protected readonly short: readonly BreadcrumbItem[] = [{ label: 'Settings' }, { label: 'Theme', route: '/settings/theme' }];
  protected readonly full: readonly BreadcrumbItem[] = [
    { label: 'Administration' },
    { label: 'Basic' },
    { label: 'Users', route: '/administration/users' },
    { label: 'User access', route: '/administration/users/access' },
  ];
  protected readonly long: readonly BreadcrumbItem[] = [
    { label: 'Administration' },
    { label: 'Intercompany reconciliation and consolidation', route: '/administration/consolidation' },
    { label: 'A very long name for a statement of the northern region and its subsidiaries', route: '/administration/statements' },
    { label: 'Q3 2026 statement of the northern region and its subsidiaries, as adjusted' },
  ];
  protected readonly single: readonly BreadcrumbItem[] = [{ label: 'Dashboard', route: '/' }];

  constructor() {
    afterNextRender(() => {
      const element = this.host.nativeElement;
      element.addEventListener('click', this.keepHere, { capture: true });
      this.destroyRef.onDestroy(() => element.removeEventListener('click', this.keepHere, { capture: true }));
    });
  }

  protected onAction(node: NavNode): void {
    this.lastEvent.set(`Pressed the action "${node.label}".`);
  }

  protected go(place: Place): void {
    this.current.set(place.route);
  }

  /** A click on a link (with the mouse, or Enter on the keyboard) stays on this page. */
  private readonly keepHere = (event: MouseEvent): void => {
    const link = (event.target as Element | null)?.closest<HTMLAnchorElement>('a[href]');
    if (!link) {
      return;
    }

    event.preventDefault();
    event.stopPropagation();
    const route = new URL(link.href).pathname;
    if (link.closest('[data-demo-menu]')) {
      this.current.set(route);
    }
    this.lastEvent.set(`Followed the link "${link.textContent?.trim()}" to ${route}.`);
  };
}
