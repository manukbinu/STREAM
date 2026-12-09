import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { linkedChannels, problem, sessionResponse, silentChannel } from '../../../testing/core';
import { AUTH_CHANNEL, type AuthChannel } from './auth-channel';
import type { AuthEvent } from './auth-models';
import { AuthService } from './auth-service';

const LOGIN = '/api/v1/auth/login';
const REFRESH = '/api/v1/auth/refresh';
const LOGOUT = '/api/v1/auth/logout';

describe('AuthService', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.useFakeTimers({ toFake: ['Date'] });
  });

  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(HttpTestingController).verify();
  });

  function setup(options: { hint?: boolean; channel?: AuthChannel } = {}) {
    if (options.hint) {
      localStorage.setItem('erp.session', '1');
    }
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: AUTH_CHANNEL, useValue: options.channel ?? silentChannel() }],
    });

    const auth = TestBed.inject(AuthService);
    const http = TestBed.inject(HttpTestingController);
    const events: AuthEvent[] = [];
    auth.events.subscribe((event) => events.push(event));
    return { auth, http, events };
  }

  async function signedIn(options: Parameters<typeof setup>[0] = {}) {
    const context = setup(options);
    const result = context.auth.signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: false });
    context.http.expectOne(LOGIN).flush(sessionResponse());
    await result;
    context.events.length = 0;
    return context;
  }

  describe('starting', () => {
    it('is initializing until it has looked for a session', () => {
      const { auth } = setup();

      expect(auth.status()).toBe('initializing');
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('makes no call at all when the browser has no hint of a session', async () => {
      const { auth, http } = setup();

      await auth.initialize();

      expect(auth.status()).toBe('anonymous');
      http.expectNone(REFRESH);
    });

    it('restores the session from the refresh cookie when the browser has a hint', async () => {
      const { auth, http, events } = setup({ hint: true });

      const started = auth.initialize();
      http.expectOne(REFRESH).flush(sessionResponse({ token: 'restored' }));
      await started;

      expect(auth.status()).toBe('authenticated');
      expect(auth.user()?.username).toBe('ada');
      expect(auth.getAccessToken()).toBe('restored');
      expect(events).toEqual([expect.objectContaining({ type: 'signed-in' })]);
    });

    it('leaves the way to the new-password page to the first navigation when the restored session must change its password', async () => {
      const { auth, http, events } = setup({ hint: true });

      const started = auth.initialize();
      http.expectOne(REFRESH).flush(sessionResponse({ user: { mustChangePassword: true } }));
      await started;

      expect(auth.mustChangePassword()).toBe(true);
      expect(events.map((event) => event.type)).toEqual(['signed-in']);
    });

    it('is simply signed out, with nothing to say, when the cookie is gone', async () => {
      const { auth, http } = setup({ hint: true });

      const started = auth.initialize();
      http.expectOne(REFRESH).flush(problem(401, 'auth.refresh_token_missing', 'You are not signed in.'), { status: 401, statusText: 'Unauthorized' });
      await started;

      expect(auth.status()).toBe('anonymous');
      expect(auth.notice()).toBeNull();
      expect(localStorage.getItem('erp.session')).toBeNull();
    });

    it('says the session has ended when the cookie is refused', async () => {
      const { auth, http } = setup({ hint: true });

      const started = auth.initialize();
      http.expectOne(REFRESH).flush(problem(401, 'auth.session_ended', 'Your session has ended.'), { status: 401, statusText: 'Unauthorized' });
      await started;

      expect(auth.status()).toBe('anonymous');
      expect(auth.notice()?.tone).toBe('warning');
      expect(localStorage.getItem('erp.session')).toBeNull();
    });

    it('starts signed out, and keeps the hint, when the server cannot be reached', async () => {
      const { auth, http } = setup({ hint: true });

      const started = auth.initialize();
      http.expectOne(REFRESH).error(new ProgressEvent('error'));
      await started;

      expect(auth.status()).toBe('anonymous');
      expect(localStorage.getItem('erp.session')).toBe('1');
    });
  });

  describe('signing in', () => {
    it('signs in, remembers that it did, and tells the other tabs', async () => {
      const channel = linkedChannels();
      const { auth, http, events } = setup({ channel: channel.first });

      const result = auth.signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: true });
      const request = http.expectOne(LOGIN);
      expect(request.request.body).toEqual({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: true });
      request.flush(sessionResponse());

      expect(await result).toEqual({ ok: true, user: expect.objectContaining({ username: 'ada' }) });
      expect(auth.isAuthenticated()).toBe(true);
      expect(auth.isReady()).toBe(true);
      expect(localStorage.getItem('erp.session')).toBe('1');
      expect(channel.first.sent).toEqual([{ type: 'signed-in', userId: 1108 }]);
      expect(events).toEqual([expect.objectContaining({ type: 'signed-in' })]);
    });

    it('keeps the person signed out, with the reason, when the credentials are wrong', async () => {
      const { auth, http } = setup();

      const result = auth.signIn({ usernameOrEmail: 'ada', password: 'wrong', rememberMe: false });
      http.expectOne(LOGIN).flush(problem(401, 'auth.invalid_credentials', 'The username or password is incorrect.'), { status: 401, statusText: 'Unauthorized' });

      const outcome = await result;
      expect(outcome.ok).toBe(false);
      expect(outcome.ok ? '' : outcome.error.code).toBe('auth.invalid_credentials');
      expect(outcome.ok ? '' : outcome.error.message).toBe('The username or password is incorrect.');
      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.getAccessToken()).toBeNull();
    });

    it('is not ready, and asks for the new password, when the administrator required one', async () => {
      const { auth, http, events } = setup();

      const result = auth.signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: false });
      http.expectOne(LOGIN).flush(sessionResponse({ user: { mustChangePassword: true } }));
      await result;

      expect(auth.isAuthenticated()).toBe(true);
      expect(auth.mustChangePassword()).toBe(true);
      expect(auth.isReady()).toBe(false);
      expect(events.map((event) => event.type)).toEqual(['signed-in', 'password-change-required']);
    });

    it('clears what the login page said about how the person got there', async () => {
      const { auth, http } = setup({ hint: true });
      const started = auth.initialize();
      http.expectOne(REFRESH).flush(problem(401, 'auth.session_ended', 'x'), { status: 401, statusText: 'Unauthorized' });
      await started;
      expect(auth.notice()).not.toBeNull();

      const result = auth.signIn({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: false });
      http.expectOne(LOGIN).flush(sessionResponse());
      await result;

      expect(auth.notice()).toBeNull();
    });
  });

  describe('keeping the session', () => {
    it('shares one refresh between everything that asks at once', async () => {
      const { auth, http } = await signedIn();

      const first = auth.refresh();
      const second = auth.refresh();
      http.expectOne(REFRESH).flush(sessionResponse({ token: 'renewed' }));

      expect(await Promise.all([first, second])).toEqual([true, true]);
      expect(auth.getAccessToken()).toBe('renewed');
    });

    it('renews a token that is about to expire before it is used, and leaves a fresh one alone', async () => {
      const { auth, http } = await signedIn();

      await auth.ensureFreshToken();
      http.expectNone(REFRESH);

      vi.setSystemTime(Date.now() + 9 * 60 * 1000); // the token lasts 10 minutes; it is renewed in the last 30 seconds
      http.expectNone(REFRESH);
      vi.setSystemTime(Date.now() + 40 * 1000);
      const renewal = auth.ensureFreshToken();
      http.expectOne(REFRESH).flush(sessionResponse({ token: 'renewed' }));
      await renewal;

      expect(auth.getAccessToken()).toBe('renewed');
    });

    it('signs the person out, with a reason, when the refresh cookie is refused', async () => {
      const { auth, http, events } = await signedIn();

      const result = auth.refresh();
      http.expectOne(REFRESH).flush(problem(401, 'auth.session_ended', 'Your session has ended.'), { status: 401, statusText: 'Unauthorized' });

      expect(await result).toBe(false);
      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.getAccessToken()).toBeNull();
      expect(auth.notice()?.tone).toBe('warning');
      expect(events).toEqual([{ type: 'signed-out', reason: 'expired' }]);
    });

    it('says it was for security when a refresh token was used twice', async () => {
      const { auth, http, events } = await signedIn();

      const result = auth.refresh();
      http.expectOne(REFRESH).flush(problem(401, 'auth.token_reuse_detected', 'Your session was ended for your security.'), { status: 401, statusText: 'Unauthorized' });
      await result;

      expect(events).toEqual([{ type: 'signed-out', reason: 'security' }]);
    });

    it('stays signed in when the server cannot be reached: it is the server that is away, not the session that is over', async () => {
      const { auth, http, events } = await signedIn();

      const result = auth.refresh();
      http.expectOne(REFRESH).error(new ProgressEvent('error'));

      expect(await result).toBe(false);
      expect(auth.isAuthenticated()).toBe(true);
      expect(events).toEqual([]);
    });

    it('does not sign the person back in with a renewal that arrives after they signed out', async () => {
      const { auth, http } = await signedIn();

      const renewal = auth.refresh();
      const signOut = auth.signOut();
      http.expectOne(LOGOUT).flush(null, { status: 204, statusText: 'No Content' });
      await signOut;
      http.expectOne(REFRESH).flush(sessionResponse({ token: 'too-late' }));

      expect(await renewal).toBe(false);
      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.getAccessToken()).toBeNull();
    });

    it('does not carry on when the cookie turns out to belong to somebody else', async () => {
      const { auth, http, events } = await signedIn();

      const result = auth.refresh();
      http.expectOne(REFRESH).flush(sessionResponse({ user: { id: 2, username: 'grace' } }));

      expect(await result).toBe(false);
      expect(auth.isAuthenticated()).toBe(false);
      expect(events).toEqual([{ type: 'signed-out', reason: 'session-changed' }]);
    });
  });

  describe('signing out', () => {
    it('ends the session on the server, here and in the other tabs', async () => {
      const channel = linkedChannels();
      const { auth, http, events } = await signedIn({ channel: channel.first });
      channel.first.sent.length = 0;

      const result = auth.signOut();
      expect(auth.signingOut()).toBe(true);
      http.expectOne(LOGOUT).flush(null, { status: 204, statusText: 'No Content' });
      await result;

      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.getAccessToken()).toBeNull();
      expect(localStorage.getItem('erp.session')).toBeNull();
      expect(auth.signingOut()).toBe(false);
      expect(channel.first.sent).toEqual([{ type: 'signed-out' }]);
      expect(events).toEqual([{ type: 'signed-out', reason: 'user' }]);
      expect(auth.notice()?.message).toBe('You have been signed out.');
    });

    it('signs out all the same when the server cannot be told', async () => {
      const { auth, http } = await signedIn();

      const result = auth.signOut();
      http.expectOne(LOGOUT).error(new ProgressEvent('error'));
      await result;

      expect(auth.isAuthenticated()).toBe(false);
    });

    it('does nothing when nobody is signed in, and asks the server once however often it is pressed', async () => {
      const { auth, http } = await signedIn();

      const first = auth.signOut();
      const second = auth.signOut();
      http.expectOne(LOGOUT).flush(null, { status: 204, statusText: 'No Content' });
      await Promise.all([first, second]);
      await auth.signOut();

      http.expectNone(LOGOUT);
    });
  });

  describe('the other tabs', () => {
    it('signs out when another tab signs out, without calling the server', async () => {
      const channel = linkedChannels();
      const { auth, http, events } = await signedIn({ channel: channel.first });

      channel.second.post({ type: 'signed-out' });

      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.notice()?.message).toBe('You were signed out in another tab.');
      expect(events).toEqual([{ type: 'signed-out', reason: 'other-tab' }]);
      http.expectNone(LOGOUT);
    });

    it('takes up the session when another tab signs in while this one shows the sign-in page', async () => {
      const channel = linkedChannels();
      const { auth, http } = setup({ channel: channel.first });
      await auth.initialize();

      channel.second.post({ type: 'signed-in', userId: 1108 });
      http.expectOne(REFRESH).flush(sessionResponse());
      await vi.waitFor(() => expect(auth.isAuthenticated()).toBe(true));
    });

    it('sends the sign-in page of this tab to the new-password page when the person who signed in elsewhere must change it', async () => {
      const channel = linkedChannels();
      const { auth, http, events } = setup({ channel: channel.first });
      await auth.initialize();

      channel.second.post({ type: 'signed-in', userId: 1108 });
      http.expectOne(REFRESH).flush(sessionResponse({ user: { mustChangePassword: true } }));
      await vi.waitFor(() => expect(auth.isAuthenticated()).toBe(true));

      expect(events.map((event) => event.type)).toEqual(['signed-in', 'password-change-required']);
    });

    it('leaves a signed-in tab alone when the same person signs in again elsewhere', async () => {
      const channel = linkedChannels();
      const { auth, http } = await signedIn({ channel: channel.first });

      channel.second.post({ type: 'signed-in', userId: 1108 });

      expect(auth.isAuthenticated()).toBe(true);
      http.expectNone(REFRESH);
    });

    it('signs out when somebody else signs in as a different user in another tab', async () => {
      const channel = linkedChannels();
      const { auth, events } = await signedIn({ channel: channel.first });

      channel.second.post({ type: 'signed-in', userId: 2 });

      expect(auth.isAuthenticated()).toBe(false);
      expect(events).toEqual([{ type: 'signed-out', reason: 'session-changed' }]);
    });
  });

  describe('the password', () => {
    it('is changed, and the requirement to change it is lifted', async () => {
      const { auth, http } = setup();
      const signIn = auth.signIn({ usernameOrEmail: 'ada', password: 'old password', rememberMe: false });
      http.expectOne(LOGIN).flush(sessionResponse({ user: { mustChangePassword: true } }));
      await signIn;

      const result = auth.changePassword('old password', 'a new, longer password');
      const request = http.expectOne('/api/v1/auth/change-password');
      expect(request.request.body).toEqual({ currentPassword: 'old password', newPassword: 'a new, longer password' });
      request.flush(null, { status: 204, statusText: 'No Content' });

      expect(await result).toEqual({ ok: true });
      expect(auth.mustChangePassword()).toBe(false);
      expect(auth.isReady()).toBe(true);
    });

    it('reports what is wrong with it, field by field', async () => {
      const { auth, http } = await signedIn();

      const result = auth.changePassword('wrong', 'short');
      http
        .expectOne('/api/v1/auth/change-password')
        .flush(problem(400, 'auth.current_password_incorrect', 'The current password is incorrect.', { errors: { currentPassword: ['The current password is incorrect.'] } }), {
          status: 400,
          statusText: 'Bad Request',
        });

      const outcome = await result;
      expect(outcome.ok).toBe(false);
      expect(outcome.ok ? {} : outcome.error.fieldErrors).toEqual({ currentPassword: ['The current password is incorrect.'] });
    });

    it('asks for a new one when the API says it is required, once', async () => {
      const { auth, events } = await signedIn();

      auth.requirePasswordChange();
      auth.requirePasswordChange();

      expect(auth.mustChangePassword()).toBe(true);
      expect(events).toEqual([{ type: 'password-change-required' }]);
    });
  });
});
