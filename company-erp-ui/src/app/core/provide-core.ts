import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { EnvironmentProviders, inject, makeEnvironmentProviders, provideAppInitializer } from '@angular/core';
import { PERMISSION_CHECKER } from '@erp/ui/tokens';
import { AuthService } from './auth/auth-service';
import { SessionRouter } from './auth/session-router';
import { PermissionStore } from './authz/permission-store';
import { apiInterceptor } from './http/api-interceptor';
import { authInterceptor } from './http/auth-interceptor';

/**
 * Everything the application's core needs, in one provider list:
 *  - the HTTP client with the two interceptors (outer: correlation, context, errors; inner: bearer token and session renewal);
 *  - the signed-in person's permissions as the library's permission checker, so `erp-button permission="..."` and `*erpHasPermission`
 *    follow what the server says;
 *  - a session restored from the refresh cookie before the first page is chosen, so a reload does not flash the sign-in page;
 *  - the router of the session's life (sign-out, forced password change).
 */
export function provideCore(): EnvironmentProviders {
  return makeEnvironmentProviders([
    provideHttpClient(withInterceptors([apiInterceptor, authInterceptor])),
    { provide: PERMISSION_CHECKER, useExisting: PermissionStore },
    provideAppInitializer(() => inject(AuthService).initialize()),
    provideAppInitializer(() => {
      inject(SessionRouter);
    }),
  ]);
}
