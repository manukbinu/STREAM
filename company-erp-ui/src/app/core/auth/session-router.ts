import { Injector, Service, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { AuthService } from './auth-service';
import { returnQuery } from './return-url';

/**
 * Sends the person where the session's life says: to the sign-in page when it ends (back to what they were doing afterwards, unless
 * they chose to leave), and to the new-password page when one is required. Guards only run when navigating; this is what moves a person
 * who is already on a page, such as when the session ends in another tab or an administrator asks for a new password.
 * Open modals are closed first, without the unsaved-changes question: there is no session to save into.
 */
@Service()
export class SessionRouter {
  constructor() {
    const auth = inject(AuthService);
    const router = inject(Router);
    const injector = inject(Injector);

    auth.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      switch (event.type) {
        case 'signed-out':
          // The component library is loaded with the pages, not with the application: ask for the modals only now, when there may be some.
          void import('@erp/ui').then(({ ModalService }) => injector.get(ModalService).closeAll());
          void router.navigate(['/login'], { queryParams: event.reason === 'user' ? {} : returnQuery(router.url) });
          break;
        case 'password-change-required':
          void router.navigate(['/change-password'], { queryParams: returnQuery(router.url) });
          break;
        case 'signed-in':
          break;
      }
    });
  }
}
