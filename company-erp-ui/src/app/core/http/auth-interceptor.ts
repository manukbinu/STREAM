import { HttpErrorResponse, type HttpInterceptorFn, type HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { isApiUrl, isAnonymousUrl } from './api-paths';

const withBearer = (request: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> =>
  token === null ? request : request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });

/**
 * The inner interceptor: puts the access token on a call and keeps the session alive while the application is used.
 *
 *  - A token that is about to expire is renewed before the call is sent, so a call is not made only to be refused.
 *  - A call refused with 401 (the token expired in flight, or the server ended the session) is repeated once with a new token. All
 *    the calls that fail together share one refresh. If the session cannot be renewed the person is signed out and the 401 stands.
 *
 * Sign-in, refresh, sign-out and the public endpoints never carry a token and never trigger a refresh.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isApiUrl(request.url) || isAnonymousUrl(request.url)) {
    return next(request);
  }

  const auth = inject(AuthService);

  return from(auth.ensureFreshToken()).pipe(
    switchMap(() => next(withBearer(request, auth.getAccessToken()))),
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && auth.isAuthenticated()) {
        return from(auth.refresh()).pipe(
          switchMap((renewed) => (renewed ? next(withBearer(request, auth.getAccessToken())) : throwError(() => error))),
        );
      }
      return throwError(() => error);
    }),
  );
};
