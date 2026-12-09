import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService, NavigationService, type NavigationNode } from '@erp/core';
import { Card, EmptyState, Page, PageHeader } from '@erp/ui';

interface Shortcut {
  readonly name: string;
  readonly route: string;
}

interface Area {
  readonly code: string;
  readonly name: string;
  readonly links: readonly Shortcut[];
}

/**
 * Where each menu of a module leads, the section it sits in left out: this is a list to pick from. A menu with several pages leads to
 * its first, and the person finds the others from there and in the menu.
 */
function links(node: NavigationNode): readonly Shortcut[] {
  if (node.kind === 'menu') {
    const route = node.route ?? node.items.find((page) => page.route !== null)?.route ?? null;
    return route === null ? [] : [{ name: node.name, route }];
  }
  return node.items.flatMap(links);
}

/** The page after signing in. The application has no business module yet, so it says where the person's access is, and nothing more. */
@Component({
  selector: 'erp-home-page',
  imports: [RouterLink, Card, EmptyState, Page, PageHeader],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class HomePage {
  private readonly auth = inject(AuthService);
  protected readonly navigation = inject(NavigationService);

  protected readonly heading = computed(() => {
    const name = this.auth.user()?.displayName.trim().split(/\s+/)[0];
    return name ? `Welcome, ${name}` : 'Welcome';
  });

  /** The places the person may go to that are about the business: everything except their own settings. */
  protected readonly areas = computed<readonly Area[]>(() =>
    this.navigation
      .modules()
      .filter((module) => module.code !== 'settings')
      .map((module) => ({ code: module.code, name: module.name, links: links(module) }))
      .filter((area) => area.links.length > 0),
  );
}
