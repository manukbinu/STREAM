import { inject } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';

/**
 * Provided by the components of this group that draw links (the main menu, the breadcrumb).
 *
 * Their links are absolute (`/administration/users`), so they have no use for the route the component happens to be drawn under.
 * Resolving them against the router's root route is what a link to an absolute path means anyway, and it removes the one thing a
 * `RouterLink` needs that is not always there: an `ActivatedRoute`. The result is that these components can be put anywhere: in the
 * application shell, in the UI kit, or in the test of a screen that does not configure a router (where the links simply go nowhere).
 */
export const ABSOLUTE_LINKS = { provide: ActivatedRoute, useFactory: () => inject(Router).routerState.root };
