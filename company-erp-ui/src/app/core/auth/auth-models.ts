import type { ApiError } from '../http/api-error';

/** The person who has signed in, as the API describes them (`GET /api/v1/me`). */
export interface SignedInUser {
  readonly id: number;
  readonly username: string;
  readonly displayName: string;
  readonly email: string | null;
  /** The administrator asked for a new password at the next sign-in: nothing else works until it is changed. */
  readonly mustChangePassword: boolean;
}

/** What signing in and renewing return. The refresh token is in an HttpOnly cookie and is never part of a body. */
export interface SessionResponse {
  readonly accessToken: string;
  readonly tokenType: string;
  readonly expiresAt: string;
  readonly expiresInSeconds: number;
  readonly user: SignedInUser;
}

export interface SignInRequest {
  readonly usernameOrEmail: string;
  readonly password: string;
  readonly rememberMe: boolean;
}

/**
 * `initializing` only exists while the application starts and looks for a session it can restore; routes never see it.
 * `authenticated` means there is an access token and a user; it says nothing about permissions (see PermissionStore).
 */
export type AuthStatus = 'initializing' | 'anonymous' | 'authenticated';

/** Why the session ended: it decides what the login page tells the person. */
export type SignOutReason =
  /** They signed out. */
  | 'user'
  /** The refresh token was no longer valid: the session timed out or an administrator ended it. */
  | 'expired'
  /** A refresh token was used twice: someone else may have had it. */
  | 'security'
  /** They signed out in another tab. */
  | 'other-tab'
  /** Someone signed in as somebody else in another tab. */
  | 'session-changed';

export type AuthEvent =
  | { readonly type: 'signed-in'; readonly user: SignedInUser }
  | { readonly type: 'signed-out'; readonly reason: SignOutReason }
  | { readonly type: 'password-change-required' };

/** What the login page says about how the person got there, once. */
export interface SessionNotice {
  readonly tone: 'info' | 'warning';
  readonly message: string;
}

export type SignInResult = { readonly ok: true; readonly user: SignedInUser } | { readonly ok: false; readonly error: ApiError };

export type ChangePasswordResult = { readonly ok: true } | { readonly ok: false; readonly error: ApiError };
