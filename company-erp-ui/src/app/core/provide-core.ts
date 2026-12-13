import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { EnvironmentProviders, inject, makeEnvironmentProviders, provideAppInitializer } from '@angular/core';
import { FILE_EXPORTER, PERMISSION_CHECKER } from '@erp/ui/tokens';
import { AuthService } from './auth/auth-service';
import { SessionRouter } from './auth/session-router';
import { PermissionStore } from './authz/permission-store';
import { apiInterceptor } from './http/api-interceptor';
import { authInterceptor } from './http/auth-interceptor';
import { FileDownloads } from './http/file-downloads';

/**
 * Everything the application's core needs, in one provider list:
 *  - the HTTP client with the two interceptors (outer: correlation, context, errors; inner: bearer token and session renewal);
 *  - the signed-in person's permissions as the library's permission checker, so `erp-button permission="..."` and `*erpHasPermission`
 *    follow what the server says;
 *  - the library's file exporter (print and download of a list or a record) as the file downloads, which ask with the person's token;
 *  - a session restored from the refresh cookie before the first page is chosen, so a reload does not flash the sign-in page;
 *  - the router of the session's life (sign-out, forced password change).
 */
export function provideCore(): EnvironmentProviders {
  return makeEnvironmentProviders([
    provideHttpClient(withInterceptors([apiInterceptor, authInterceptor])),
    { provide: PERMISSION_CHECKER, useExisting: PermissionStore },
    // Print and export menus make their files with the person's token, through the one place that does it.
    { provide: FILE_EXPORTER, useExisting: FileDownloads },
    provideAppInitializer(() => inject(AuthService).initialize()),
    provideAppInitializer(() => {
      inject(SessionRouter);
    }),
  ]);
}
