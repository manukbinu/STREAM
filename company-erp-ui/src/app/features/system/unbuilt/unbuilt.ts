import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { NavigationService } from '@erp/core';
import { Button, ErrorPage, PlaceholderPage } from '@erp/ui';
import { filter, map } from 'rxjs';

/**
 * Where a route lands that no screen answers yet. If the menu has an entry for it (the server lists screens that arrive in later
 * stages), it is a placeholder with that entry's name: the menu is complete and honest about what is not built. If the menu has no
 * such entry, there is no such page.
 */
@Component({
  selector: 'erp-unbuilt-page',
  imports: [Button, ErrorPage, PlaceholderPage],
  templateUrl: './unbuilt.html',
})
export class UnbuiltPage {
  private readonly router = inject(Router);
  private readonly navigation = inject(NavigationService);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  protected readonly entry = computed(() => this.navigation.trail(this.url()).at(-1) ?? null);

  protected goHome(): void {
    void this.router.navigateByUrl('/');
  }
}
