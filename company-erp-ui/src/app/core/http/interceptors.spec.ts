import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting, type TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { problem, sessionResponse, silentChannel } from '../../../testing/core';
import { AUTH_CHANNEL } from '../auth/auth-channel';
import { AuthService } from '../auth/auth-service';
import { PermissionStore } from '../authz/permission-store';
import { WorkingContextStore } from '../context/working-context-store';
import { NavigationService } from '../navigation/navigation-service';
import { ApiError } from './api-error';
import { apiInterceptor } from './api-interceptor';
import { authInterceptor } from './auth-interceptor';

/** Answers a request the way the API refuses an expired token. */
const refuseAsUnauthorized = (sent: TestRequest, code = 'unauthorized') =>
  sent.flush(problem(401, code, 'Authentication is required.'), { status: 401, statusText: 'Unauthorized' });

describe('HTTP interceptors', () => {
  const observedByPermissions = vi.fn();
  const observedByNavigation = vi.fn();
  const observedByContext = vi.fn();
  const refusedByContext = vi.fn();
  let contextHeaders: Record<string, string> = {};
  /** It is still being looked up where the person works; `known` is what ends it. */
  let resolving = false;
  let known: () => void = () => undefined;

  beforeEach(() => {
    localStorage.clear();
    contextHeaders = {};
    resolving = false;
    observedByPermissions.mockClear();
    observedByNavigation.mockClear();
    observedByContext.mockClear();
    refusedByContext.mockClear();

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([apiInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: AUTH_CHANNEL, useValue: silentChannel() },
        { provide: PermissionStore, useValue: { observe: observedByPermissions } },
        { provide: NavigationService, useValue: { observe: observedByNavigation } },
        {
          provide: WorkingContextStore,
          useValue: {
            headers: () => contextHeaders,
            observeAuthz: observedByContext,
            refused: refusedByContext,
            resolving: () => resolving,
            resolved: () => new Promise<void>((resolve) => (known = resolve)),
          },
        },
      ],
    });
  });

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const client = () => TestBed.inject(HttpClient);
  const auth = () => TestBed.inject(AuthService);

  /** The interceptors work across a microtask (the token may need renewing first), so the request appears a moment later. */
  async function request(url: string, method?: string): Promise<TestRequest> {
    let found: TestRequest | undefined;
    await vi.waitFor(() => {
      found = http().expectOne((candidate) => candidate.url === url && (method === undefined || candidate.method === method));
    });
    return found as TestRequest;
  }

  async function signIn(token = 'token-1', expiresInSeconds = 600) {
    const result = auth().signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: false });
    (await request('/api/v1/auth/login')).flush(sessionResponse({ token, expiresInSeconds }));
    await result;
  }

  it('leaves calls that are not to the API alone', async () => {
    const call = firstValueFrom(client().get('/assets/logo.svg', { responseType: 'text' }));
    const sent = await request('/assets/logo.svg');
    sent.flush('<svg/>');
    await call;

    expect(sent.request.headers.keys()).toEqual([]);
  });

  it('gives every API call a correlation id the services accept', async () => {
    const call = firstValueFrom(client().get('/api/v1/public/branding'));
    const sent = await request('/api/v1/public/branding');
    sent.flush({});
    await call;

    expect(sent.request.headers.get('X-Correlation-Id')).toMatch(/^[0-9a-f]{32}$/);
  });

  it('sends the bearer token on a call that needs it, and not on one that is open to everyone', async () => {
    await signIn('the-token');

    const open = firstValueFrom(client().get('/api/v1/public/branding'));
    const sentOpen = await request('/api/v1/public/branding');
    sentOpen.flush({});
    await open;

    const closed = firstValueFrom(client().get('/api/v1/me/permissions'));
    const sentClosed = await request('/api/v1/me/permissions');
    sentClosed.flush({ version: 1, permissions: [] });
    await closed;

    expect(sentOpen.request.headers.has('Authorization')).toBe(false);
    expect(sentClosed.request.headers.get('Authorization')).toBe('Bearer the-token');
  });

  it('marks the calls that use the refresh cookie as coming from the web application, and only those', async () => {
    const login = auth().signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: false });
    const sentLogin = await request('/api/v1/auth/login');
    sentLogin.flush(sessionResponse());
    await login;

    const other = firstValueFrom(client().get('/api/v1/me'));
    const sentOther = await request('/api/v1/me');
    sentOther.flush({});
    await other;

    expect(sentLogin.request.headers.get('X-Erp-Client')).toBe('web');
    expect(sentLogin.request.headers.has('Authorization')).toBe(false);
    expect(sentOther.request.headers.has('X-Erp-Client')).toBe(false);
  });

  it('puts the working context on the calls that are about a company, and not on the ones that are not', async () => {
    contextHeaders = { 'X-Company-Id': '7', 'X-Branch-Id': '9', 'X-Financial-Period-Id': '31' };

    const about = firstValueFrom(client().get('/api/v1/administration/companies'));
    const sentAbout = await request('/api/v1/administration/companies');
    sentAbout.flush([]);
    await about;

    const notAbout = firstValueFrom(client().get('/api/v1/me/permissions'));
    const sentNotAbout = await request('/api/v1/me/permissions');
    sentNotAbout.flush({});
    await notAbout;

    expect(sentAbout.request.headers.get('X-Company-Id')).toBe('7');
    expect(sentAbout.request.headers.get('X-Branch-Id')).toBe('9');
    expect(sentAbout.request.headers.get('X-Financial-Period-Id')).toBe('31');
    expect(sentNotAbout.request.headers.has('X-Company-Id')).toBe(false);
  });

  describe('when the access token has expired', () => {
    it('renews it and repeats the call, once, however many calls failed together', async () => {
      await signIn('old-token');

      const first = firstValueFrom(client().get('/api/v1/me/permissions'));
      const second = firstValueFrom(client().get('/api/v1/me/navigation'));
      const sentFirst = await request('/api/v1/me/permissions');
      const sentSecond = await request('/api/v1/me/navigation');
      expect(sentFirst.request.headers.get('Authorization')).toBe('Bearer old-token');
      refuseAsUnauthorized(sentFirst);
      refuseAsUnauthorized(sentSecond);

      (await request('/api/v1/auth/refresh')).flush(sessionResponse({ token: 'new-token' }));
      const repeatedFirst = await request('/api/v1/me/permissions');
      const repeatedSecond = await request('/api/v1/me/navigation');
      repeatedFirst.flush({ version: 2, permissions: [] });
      repeatedSecond.flush({ version: 2, modules: [] });

      expect(repeatedFirst.request.headers.get('Authorization')).toBe('Bearer new-token');
      expect(repeatedSecond.request.headers.get('Authorization')).toBe('Bearer new-token');
      await expect(first).resolves.toEqual({ version: 2, permissions: [] });
      await expect(second).resolves.toEqual({ version: 2, modules: [] });
    });

    it('signs the person out, and fails the call, when the session cannot be renewed', async () => {
      await signIn();

      const call = firstValueFrom(client().get('/api/v1/me/permissions'));
      const outcome = call.catch((error: unknown) => error);
      refuseAsUnauthorized(await request('/api/v1/me/permissions'), 'auth.session_ended');
      (await request('/api/v1/auth/refresh')).flush(problem(401, 'auth.session_ended', 'Your session has ended.'), { status: 401, statusText: 'Unauthorized' });

      const error = (await outcome) as ApiError;
      expect(error).toBeInstanceOf(ApiError);
      expect(error.status).toBe(401);
      expect(auth().isAuthenticated()).toBe(false);
    });

    it('does not try to renew the session because a sign-in was refused', async () => {
      const result = auth().signIn({ usernameOrEmail: 'ada', password: 'wrong', rememberMe: false });
      refuseAsUnauthorized(await request('/api/v1/auth/login'), 'auth.invalid_credentials');

      expect((await result).ok).toBe(false);
      http().expectNone('/api/v1/auth/refresh');
    });
  });

  it('renews a token that is about to expire before the call is sent', async () => {
    await signIn('short-lived', 20); // twenty seconds is inside the renewal margin

    const call = firstValueFrom(client().get('/api/v1/me/permissions'));
    (await request('/api/v1/auth/refresh')).flush(sessionResponse({ token: 'renewed' }));
    const sent = await request('/api/v1/me/permissions');
    sent.flush({});
    await call;

    expect(sent.request.headers.get('Authorization')).toBe('Bearer renewed');
  });

  describe('failures', () => {
    it('arrive as an ApiError with the problem the server described and the id to quote', async () => {
      const call = firstValueFrom(client().post('/api/v1/administration/companies', {}));
      const outcome = call.catch((error: unknown) => error);
      const sent = await request('/api/v1/administration/companies');
      sent.flush(problem(400, 'bad_request', 'Fix the fields.', { errors: { name: ['Enter a name.'] } }), { status: 400, statusText: 'Bad Request' });

      const error = (await outcome) as ApiError;
      expect(error).toBeInstanceOf(ApiError);
      expect(error.code).toBe('bad_request');
      expect(error.fieldErrors).toEqual({ name: ['Enter a name.'] });
      expect(error.correlationId).toBe(sent.request.headers.get('X-Correlation-Id'));
    });

    it('arrive as an ApiError with the problem the server described even when a file was asked for, and its body came as bytes', async () => {
      const call = firstValueFrom(client().get('/api/v1/procurement/items/export', { responseType: 'blob', params: { format: 'pdf' } }));
      const sent = await request('/api/v1/procurement/items/export');
      sent.flush(new Blob([JSON.stringify(problem(422, 'export.too_many_rows', 'The list has 12,000 rows, and at most 5,000 can be put in a file. Narrow it by search or by the filters.'))], { type: 'application/problem+json' }), {
        status: 422,
        statusText: 'Unprocessable Entity',
      });

      const failure = await call.catch((error: unknown) => error);
      expect(failure).toBeInstanceOf(ApiError);
      expect(failure).toMatchObject({ status: 422, code: 'export.too_many_rows' });
      expect((failure as ApiError).message).toContain('Narrow it by search or by the filters.');
    });

    it('arrive as what their status says when a file was asked for and what came back is not JSON', async () => {
      const call = firstValueFrom(client().get('/api/v1/procurement/items/export', { responseType: 'blob' }));
      const sent = await request('/api/v1/procurement/items/export');
      sent.flush(new Blob(['<html>Bad gateway</html>'], { type: 'text/html' }), { status: 502, statusText: 'Bad Gateway' });

      const failure = await call.catch((error: unknown) => error);
      expect(failure).toBeInstanceOf(ApiError);
      expect(failure).toMatchObject({ status: 502, code: 'internal_error' });
    });

    it('arrive as a network failure when the server does not answer', async () => {
      const call = firstValueFrom(client().get('/api/v1/public/branding'));
      const outcome = call.catch((error: unknown) => error);
      (await request('/api/v1/public/branding')).error(new ProgressEvent('error'));

      expect(await outcome).toEqual(expect.objectContaining({ isNetworkFailure: true, code: 'network_error' }));
    });

    it('make the person change the password when the API says one is required', async () => {
      await signIn();
      const outcome = firstValueFrom(client().get('/api/v1/me/permissions')).catch((error: unknown) => error);
      (await request('/api/v1/me/permissions')).flush(problem(403, 'auth.password_change_required', 'Change your password first.'), { status: 403, statusText: 'Forbidden' });
      await outcome;

      expect(auth().mustChangePassword()).toBe(true);
    });
  });

  it('tells the permission store and the menu about the version of the permissions a response carries', async () => {
    const call = firstValueFrom(client().get('/api/v1/administration/companies'));
    (await request('/api/v1/administration/companies')).flush([], { headers: { 'X-Authz-Version': '2321' } });
    await call;

    expect(observedByPermissions).toHaveBeenCalledWith(2321);
    expect(observedByNavigation).toHaveBeenCalledWith(2321);
    expect(observedByContext).toHaveBeenCalledWith(2321);
  });

  it('tells the working context when the server refuses the one a call carried, and only then', async () => {
    contextHeaders = { 'X-Company-Id': '7' };
    const refused = firstValueFrom(client().get('/api/v1/administration/branches')).catch((error: unknown) => error);
    (await request('/api/v1/administration/branches')).flush(problem(403, 'context.company_not_authorized', 'You cannot work in that company.'), { status: 403, statusText: 'Forbidden' });
    expect(await refused).toEqual(expect.objectContaining({ code: 'context.company_not_authorized' }));
    expect(refusedByContext).toHaveBeenCalledExactlyOnceWith('context.company_not_authorized');

    const other = firstValueFrom(client().get('/api/v1/administration/branches')).catch((error: unknown) => error);
    (await request('/api/v1/administration/branches')).flush(problem(403, 'auth.permission_denied', 'No.'), { status: 403, statusText: 'Forbidden' });
    await other;
    expect(refusedByContext).toHaveBeenCalledTimes(1);
  });

  describe('a call that leaves before it is known where the person works', () => {
    const record = '/api/v1/operations/rfqs/5';
    const refuse = (sent: TestRequest, code = 'context.company_required') => sent.flush(problem(400, code, 'Select the company you are working in to continue.'), { status: 400, statusText: 'Bad Request' });

    it('is made again once it is known, when the server refused it for naming no company: a link that is opened in a new tab opens what it names', async () => {
      resolving = true;
      const call = firstValueFrom(client().get(record));
      const early = await request(record);
      refuse(early);
      await new Promise((resolve) => setTimeout(resolve));
      http().expectNone(record);

      [contextHeaders, resolving] = [{ 'X-Company-Id': '7' }, false];
      known();
      const again = await request(record);
      again.flush({ id: 5 });

      expect(await call).toEqual({ id: 5 });
      expect(early.request.headers.has('X-Company-Id')).toBe(false);
      expect(again.request.headers.get('X-Company-Id')).toBe('7');
      expect(again.request.headers.get('X-Correlation-Id')).toBe(early.request.headers.get('X-Correlation-Id'));
      expect(refusedByContext).not.toHaveBeenCalled();
    });

    it('is made again only once: when there is no company to name even then, the person is asked for one', async () => {
      resolving = true;
      const call = firstValueFrom(client().get(record)).catch((error: unknown) => error);
      refuse(await request(record));
      await new Promise((resolve) => setTimeout(resolve));
      known();
      refuse(await request(record));

      expect(await call).toEqual(expect.objectContaining({ code: 'context.company_required' }));
      expect(refusedByContext).toHaveBeenCalledExactlyOnceWith('context.company_required');
    });

    it('is not made again for another refusal, nor when it left with everything there was to say', async () => {
      resolving = true;
      const early = firstValueFrom(client().get(record)).catch((error: unknown) => error);
      refuse(await request(record), 'context.company_not_authorized');
      expect(await early).toEqual(expect.objectContaining({ code: 'context.company_not_authorized' }));

      resolving = false;
      const late = firstValueFrom(client().get(record)).catch((error: unknown) => error);
      refuse(await request(record), 'context.branch_required');
      expect(await late).toEqual(expect.objectContaining({ code: 'context.branch_required' }));
      expect(refusedByContext.mock.calls).toEqual([['context.company_not_authorized'], ['context.branch_required']]);
    });
  });

  it('hears about a newer version on a refusal too, and ignores a header that is not a number', async () => {
    const refused = firstValueFrom(client().get('/api/v1/administration/companies')).catch((error: unknown) => error);
    (await request('/api/v1/administration/companies')).flush(problem(403, 'forbidden', 'No.'), { status: 403, statusText: 'Forbidden', headers: { 'X-Authz-Version': '7' } });
    await refused;
    const odd = firstValueFrom(client().get('/api/v1/administration/branches'));
    (await request('/api/v1/administration/branches')).flush([], { headers: { 'X-Authz-Version': 'soon' } });
    await odd;

    expect(observedByPermissions).toHaveBeenCalledExactlyOnceWith(7);
  });
});
