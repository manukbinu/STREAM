import { HttpErrorResponse, HttpEventType, type HttpEvent, type HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, map, of, switchMap, tap, throwError, type Observable } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { NavigationService } from '../navigation/navigation-service';
import { PermissionStore } from '../authz/permission-store';
import { CONTEXT_NOT_NAMED, WorkingContextStore } from '../context/working-context-store';
import { ApiError } from './api-error';
import { ErpHeaders, WEB_CLIENT, isApiUrl, isContextFreeUrl, isCookieAuthUrl } from './api-paths';
import { newCorrelationId } from './correlation-id';

/** The text of a blob: `Blob.text()` where there is one, else what a `FileReader` reads. */
function textOf(blob: Blob): Promise<string> {
  if (typeof blob.text === 'function') {
    return blob.text();
  }

  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result ?? ''));
    reader.onerror = () => reject(reader.error);
    reader.readAsText(blob);
  });
}

/**
 * A file that was asked for with `responseType: 'blob'` and refused arrives with the problem the server described as a blob, whose text is the JSON of
 * the problem. It is read, so that the failure is the same `ApiError` as any other (`export.too_many_rows` and the words that say how many); a body that
 * is not JSON is left as it is, and the failure is what its status says.
 */
function readable(error: unknown): Observable<unknown> {
  if (!(error instanceof HttpErrorResponse) || !(error.error instanceof Blob)) {
    return of(error);
  }

  return from(textOf(error.error)).pipe(
    map((text) => {
      try {
        return new HttpErrorResponse({ error: JSON.parse(text) as unknown, headers: error.headers, status: error.status, statusText: error.statusText, url: error.url ?? undefined });
      } catch {
        return error;
      }
    }),
    catchError(() => of(error)),
  );
}

/**
 * The outer interceptor for every call to the API. It makes the call recognisable (a correlation id the server logs and echoes), says
 * where it is made (the working context headers, and the client header on the calls that use the refresh cookie), and makes every
 * failure the same kind of failure: an `ApiError`.
 *
 * It also listens: every response carries the version of the caller's permissions (`X-Authz-Version`), and a newer one than the page has
 * means a menu or a button may have changed, so the permissions and the menu are fetched again while the person keeps working.
 *
 * A page that was opened by a link or loaded again may ask for its record before this tab knows where the person works. The server refuses such a call for naming no
 * company, having done nothing; it is made once more when that is known, so that the link opens what it names. (Holding every call back until then would keep
 * waiting what needs no company, such as the look of the application.)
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
  const namesContext = !isContextFreeUrl(request.url);

  const observe = (value: string | null | undefined) => {
    const version = Number(value);
    if (value && Number.isFinite(version)) {
      permissions.observe(version);
      navigation.observe(version);
      context.observeAuthz(version);
    }
  };

  /** `early`: it leaves before it is known where the person works. */
  const send = (early: boolean): Observable<HttpEvent<unknown>> => {
    let headers = request.headers.set(ErpHeaders.correlationId, correlationId);
    if (isCookieAuthUrl(request.url)) {
      headers = headers.set(ErpHeaders.client, WEB_CLIENT);
    }
    if (namesContext) {
      for (const [name, value] of Object.entries(context.headers())) {
        headers = headers.set(name, value);
      }
    }

    return next(request.clone({ headers })).pipe(
      tap((event) => {
        if (event.type === HttpEventType.Response) {
          observe(event.headers.get(ErpHeaders.authzVersion));
        }
      }),
      catchError((failure: unknown) =>
        readable(failure).pipe(
          switchMap((error) => {
            if (error instanceof HttpErrorResponse) {
              observe(error.headers?.get(ErpHeaders.authzVersion));
            }

            const apiError = ApiError.from(error, correlationId);
            if (early && CONTEXT_NOT_NAMED.has(apiError.code)) {
              return from(context.resolved()).pipe(switchMap(() => send(false)));
            }
            if (apiError.code === 'auth.password_change_required') {
              auth.requirePasswordChange();
            }
            if (apiError.code.startsWith('context.')) {
              context.refused(apiError.code);
            }
            return throwError(() => apiError);
          }),
        ),
      ),
    );
  };

  return send(namesContext && context.resolving());
};
