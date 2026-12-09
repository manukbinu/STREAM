import { HttpErrorResponse, HttpEventType, type HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, tap, throwError } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { NavigationService } from '../navigation/navigation-service';
import { PermissionStore } from '../authz/permission-store';
import { WorkingContextStore } from '../context/working-context-store';
import { ApiError } from './api-error';
import { ErpHeaders, WEB_CLIENT, isApiUrl, isContextFreeUrl, isCookieAuthUrl } from './api-paths';
import { newCorrelationId } from './correlation-id';

/**
 * The outer interceptor for every call to the API. It makes the call recognisable (a correlation id the server logs and echoes), says
 * where it is made (the working context headers, and the client header on the calls that use the refresh cookie), and makes every
 * failure the same kind of failure: an `ApiError`.
 *
 * It also listens: every response carries the version of the caller's permissions (`X-Authz-Version`), and a newer one than the page has
 * means a menu or a button may have changed, so the permissions and the menu are fetched again while the person keeps working.
 *
 * Renewing the session is the inner interceptor's job (auth-interceptor.ts), so by the time an error reaches this one it is final.
 */
export const apiInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isApiUrl(request.url)) {
    return next(request);
  }

  const auth = inject(AuthService);
  const permissions = inject(PermissionStore);
  const navigation = inject(NavigationService);
  const context = inject(WorkingContextStore);

  const correlationId = newCorrelationId();
  let headers = request.headers.set(ErpHeaders.correlationId, correlationId);
  if (isCookieAuthUrl(request.url)) {
    headers = headers.set(ErpHeaders.client, WEB_CLIENT);
  }
  if (!isContextFreeUrl(request.url)) {
    for (const [name, value] of Object.entries(context.headers())) {
      headers = headers.set(name, value);
    }
  }

  const observe = (value: string | null | undefined) => {
    const version = Number(value);
    if (value && Number.isFinite(version)) {
      permissions.observe(version);
      navigation.observe(version);
      context.observeAuthz(version);
    }
  };

  return next(request.clone({ headers })).pipe(
    tap((event) => {
      if (event.type === HttpEventType.Response) {
        observe(event.headers.get(ErpHeaders.authzVersion));
      }
    }),
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse) {
        observe(error.headers?.get(ErpHeaders.authzVersion));
      }

      const apiError = ApiError.from(error, correlationId);
      if (apiError.code === 'auth.password_change_required') {
        auth.requirePasswordChange();
      }
      if (apiError.code.startsWith('context.')) {
        context.refused(apiError.code);
      }
      return throwError(() => apiError);
    }),
  );
};
