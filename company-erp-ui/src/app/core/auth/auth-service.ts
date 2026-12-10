import { HttpClient } from '@angular/common/http';
import { DOCUMENT, DestroyRef, Service, computed, inject, signal } from '@angular/core';
import { Subject, firstValueFrom, timeout } from 'rxjs';
import { ApiError } from '../http/api-error';
import { API_PREFIX } from '../http/api-paths';
import { AUTH_CHANNEL, type AuthMessage } from './auth-channel';
import type {
  AuthEvent,
  AuthStatus,
  ChangePasswordResult,
  SessionNotice,
  SessionResponse,
  SignInRequest,
  SignInResult,
  SignOutReason,
  SignedInUser,
} from './auth-models';

/** The browser remembers THAT a session may exist (never who or what): without it, a visit to the login page makes no failing call. */
const SESSION_HINT_KEY = 'erp.session';
/** One refresh at a time across every tab of the browser: they share one refresh cookie, which rotates on each use. */
const REFRESH_LOCK = 'erp-auth-refresh';
/** An access token that will stop working within this long is renewed before it is used. */
const RENEW_MARGIN_MS = 30_000;
const RESTORE_TIMEOUT_MS = 10_000;
const SIGN_OUT_TIMEOUT_MS = 5_000;

const NOTICES: Readonly<Record<SignOutReason, SessionNotice | null>> = {
  user: { tone: 'info', message: 'You have been signed out.' },
  expired: { tone: 'warning', message: 'Your session has ended. Sign in again.' },
  security: { tone: 'warning', message: 'Your session was ended for your security. Sign in again.' },
  'other-tab': { tone: 'info', message: 'You were signed out in another tab.' },
  'session-changed': { tone: 'warning', message: 'Someone signed in as a different user in another tab. Sign in again.' },
};

/**
 * Who is signed in, and the credentials that prove it.
 *
 *  - The access token lives only in memory (here), never in storage a script could read. It is short-lived and carries just a user id and
 *    a session id.
 *  - The refresh token is an HttpOnly cookie the browser sends to `/api/v1/auth/*` by itself. `refresh()` exchanges it for a new access
 *    token (and the server rotates the cookie); it is single-flight in this tab, and serialised across tabs with a Web Lock, so two tabs
 *    never present the same cookie at once.
 *  - A refresh is made when a request is about to be sent with a token that is about to expire (`ensureFreshToken`), and when the API
 *    answers 401 (`refresh`, then the request is repeated). It is made only when the application is used, so a session that nobody is
 *    using still times out on the server's idle clock.
 *  - Tabs tell each other about sign-in and sign-out through `AUTH_CHANNEL`: signing out in one signs out all; somebody else signing in
 *    as a different user never leaves a tab showing the first person's data on the second person's cookie.
 *
 * Nothing here navigates: `events` says what happened, and `SessionRouter` decides where to go.
 */
@Service()
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly channel = inject(AUTH_CHANNEL);

  private accessToken: { readonly value: string; readonly renewAt: number } | null = null;
  private refreshing: Promise<boolean> | null = null;
  /** Counts the times a session has ended, so an answer that arrives for a session that has since ended can be told from a current one. */
  private generation = 0;

  private readonly state = signal<{ readonly status: AuthStatus; readonly user: SignedInUser | null }>({ status: 'initializing', user: null });
  private readonly signingOutState = signal(false);
  private readonly noticeState = signal<SessionNotice | null>(null);

  readonly status = computed(() => this.state().status);
  readonly user = computed(() => this.state().user);
  readonly isAuthenticated = computed(() => this.state().status === 'authenticated');
  /** Signed in, but the first thing to do is choose a new password. */
  readonly mustChangePassword = computed(() => this.state().user?.mustChangePassword === true);
  /** Signed in and free to use the application: what loads permissions, the menu and the preferences. */
  readonly isReady = computed(() => this.isAuthenticated() && !this.mustChangePassword());
  readonly signingOut = this.signingOutState.asReadonly();
  /** What the login page should tell the person about why they are there. Cleared when they sign in or dismiss it. */
  readonly notice = this.noticeState.asReadonly();

  /** What happened to the session. A single place to react to it. */
  readonly events = new Subject<AuthEvent>();

  constructor() {
    const stop = this.channel.subscribe((message) => this.onOtherTab(message));
    inject(DestroyRef).onDestroy(() => {
      stop();
      this.events.complete();
    });
  }

  /** The bearer token for a request, or null when nobody is signed in. */
  getAccessToken(): string | null {
    return this.accessToken?.value ?? null;
  }

  /** Called once while the application starts: restores the session if the browser holds a refresh cookie that still works. */
  async initialize(): Promise<void> {
    if (this.state().status !== 'initializing') {
      return;
    }

    if (this.hasHint()) {
      await this.refresh(RESTORE_TIMEOUT_MS);
    }

    if (this.state().status === 'initializing') {
      this.state.set({ status: 'anonymous', user: null });
    }
  }

  async signIn(request: SignInRequest): Promise<SignInResult> {
    try {
      const response = await firstValueFrom(this.http.post<SessionResponse>(`${API_PREFIX}/auth/login`, request));
      this.noticeState.set(null);
      this.begin(response);
      this.channel.post({ type: 'signed-in', userId: response.user.id });
      this.events.next({ type: 'signed-in', user: response.user });
      if (response.user.mustChangePassword) {
        this.events.next({ type: 'password-change-required' });
      }
      return { ok: true, user: response.user };
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
  }

  /** Ends the session on the server, then here, then in every other tab. Always ends up signed out. */
  async signOut(): Promise<void> {
    if (!this.isAuthenticated() || this.signingOutState()) {
      return;
    }

    this.signingOutState.set(true);
    try {
      await firstValueFrom(this.http.post<void>(`${API_PREFIX}/auth/logout`, null).pipe(timeout(SIGN_OUT_TIMEOUT_MS)));
    } catch {
      // The server could not be told. The person asked to leave, so they leave; the session ends on its own clock.
    } finally {
      this.signingOutState.set(false);
    }

    this.end('user');
    this.channel.post({ type: 'signed-out' });
  }

  /**
   * Exchanges the refresh cookie for a new access token. Resolves to whether there is a usable session afterwards. A refresh that fails
   * because the cookie is no good ends the session; one that fails because the server cannot be reached does not (the person is still
   * signed in, the server is just away), so a call that needs it can fail with its own error.
   */
  refresh(waitMs?: number): Promise<boolean> {
    this.refreshing ??= this.withLock(() => this.exchange(waitMs)).finally(() => {
      this.refreshing = null;
    });
    return this.refreshing;
  }

  /** Renews the access token if it is about to expire. Called before a request is sent. */
  async ensureFreshToken(): Promise<void> {
    if (this.accessToken !== null && Date.now() >= this.accessToken.renewAt) {
      await this.refresh();
    }
  }

  async changePassword(currentPassword: string, newPassword: string): Promise<ChangePasswordResult> {
    try {
      await firstValueFrom(this.http.post<void>(`${API_PREFIX}/auth/change-password`, { currentPassword, newPassword }));
      // The server ended the person's other sessions; this one carries on.
      this.state.update((current) => (current.user ? { ...current, user: { ...current.user, mustChangePassword: false } } : current));
      return { ok: true };
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
  }

  /** Asks for a reset link to be emailed. The server answers the same whether or not anybody has that name or address. */
  async requestPasswordReset(usernameOrEmail: string): Promise<ChangePasswordResult> {
    try {
      await firstValueFrom(this.http.post<void>(`${API_PREFIX}/auth/forgot-password`, { usernameOrEmail }));
      return { ok: true };
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
  }

  /** Sets a new password with the token from an emailed link. The server ends every session of that person. */
  async resetPassword(token: string, newPassword: string): Promise<ChangePasswordResult> {
    try {
      await firstValueFrom(this.http.post<void>(`${API_PREFIX}/auth/reset-password`, { token, newPassword }));
      return { ok: true };
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
  }

  /** The API said a new password is required (an administrator asked for it while the person was working). */
  requirePasswordChange(): void {
    const user = this.state().user;
    if (user && !user.mustChangePassword) {
      this.state.set({ status: 'authenticated', user: { ...user, mustChangePassword: true } });
      this.events.next({ type: 'password-change-required' });
    }
  }

  dismissNotice(): void {
    this.noticeState.set(null);
  }

  // --- the session -----------------------------------------------------------------------------------------------------------

  private async exchange(waitMs?: number): Promise<boolean> {
    const generation = this.generation;
    try {
      let call = this.http.post<SessionResponse>(`${API_PREFIX}/auth/refresh`, null);
      if (waitMs !== undefined) {
        call = call.pipe(timeout(waitMs));
      }
      const response = await firstValueFrom(call);

      // The person signed out (or the session ended some other way) while this was on its way: the answer belongs to a session that is gone.
      if (generation !== this.generation) {
        return false;
      }

      const current = this.state().user;
      if (current !== null && current.id !== response.user.id) {
        // The cookie now belongs to somebody else: what this tab shows is not theirs. Start over.
        this.end('session-changed');
        return false;
      }

      const before = this.state().status;
      this.begin(response);
      if (before !== 'authenticated') {
        this.events.next({ type: 'signed-in', user: response.user });
        // While the application is starting, the first navigation and its guards send the person to the new-password page; a person
        // who was looking at the sign-in page when another tab signed in has to be told to go there.
        if (response.user.mustChangePassword && before === 'anonymous') {
          this.events.next({ type: 'password-change-required' });
        }
      }
      return true;
    } catch (cause) {
      const error = ApiError.from(cause);
      if (generation !== this.generation) {
        return false;
      }
      if (error.status === 401 || error.status === 403) {
        // No cookie at all is simply "not signed in"; any other refusal means a session that was, and is not any more.
        const quiet = error.code === 'auth.refresh_token_missing';
        this.end(error.code === 'auth.token_reuse_detected' ? 'security' : 'expired', quiet);
      }
      return false;
    }
  }

  private begin(response: SessionResponse): void {
    this.accessToken = { value: response.accessToken, renewAt: Date.now() + response.expiresInSeconds * 1000 - RENEW_MARGIN_MS };
    this.state.set({ status: 'authenticated', user: response.user });
    this.rememberSession();
  }

  /** Forgets the session in this tab. `quiet` ends it without a word to the person (a cold start with no cookie). */
  private end(reason: SignOutReason, quiet = false): void {
    const wasSignedIn = this.state().status === 'authenticated';
    this.generation++;
    this.accessToken = null;
    this.state.set({ status: 'anonymous', user: null });
    this.forgetSession();

    if (wasSignedIn) {
      this.noticeState.set(NOTICES[reason]);
      this.events.next({ type: 'signed-out', reason });
    } else if (!quiet && reason !== 'user') {
      this.noticeState.set(NOTICES[reason]);
    }
  }

  private onOtherTab(message: AuthMessage): void {
    if (message.type === 'signed-out') {
      if (this.isAuthenticated()) {
        this.end('other-tab');
      }
      return;
    }

    const current = this.state().user;
    if (current === null) {
      // Signed in elsewhere while this tab was showing the login page: the shared cookie has the session, so take it up.
      if (this.state().status === 'anonymous') {
        void this.refresh();
      }
    } else if (current.id !== message.userId) {
      this.end('session-changed');
    }
  }

  private async withLock<T>(work: () => Promise<T>): Promise<T> {
    const locks = this.document.defaultView?.navigator?.locks;
    return locks ? locks.request(REFRESH_LOCK, work) : work();
  }

  // --- the browser's hint ----------------------------------------------------------------------------------------------------

  private storage(): Storage | null {
    try {
      return this.document.defaultView?.localStorage ?? null;
    } catch {
      return null;
    }
  }

  private hasHint(): boolean {
    try {
      return this.storage()?.getItem(SESSION_HINT_KEY) === '1';
    } catch {
      return false;
    }
  }

  private rememberSession(): void {
    try {
      this.storage()?.setItem(SESSION_HINT_KEY, '1');
    } catch {
      // Storage may be full or blocked; the session still works, only a later visit cannot be restored quietly.
    }
  }

  private forgetSession(): void {
    try {
      this.storage()?.removeItem(SESSION_HINT_KEY);
    } catch {
      // See above.
    }
  }
}
