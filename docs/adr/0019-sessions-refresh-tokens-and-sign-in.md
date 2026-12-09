# 0019. Sessions, refresh tokens and sign-in

Status: Accepted (2026-12-09). Built in Stage 3. The lifetimes marked *assumed* are for the client to confirm.

## Context

An access token lives ten minutes ([0018](0018-access-tokens-and-signing-keys.md)), so staying signed in is the refresh token's job, and the refresh token is the thing worth stealing. Sign-in itself is the thing worth guessing at.

## Decision

**Sessions and refresh tokens.** Every sign-in creates a session; a session owns a chain of refresh tokens. A refresh token is 256 random bits, shown once, and only its SHA-256 is stored. Every use spends the token and issues its successor (`parent_id` links them).

- **Reuse.** A spent token presented again within `Auth:RefreshReuseLeeway` (10 s, *assumed*) is a duplicate request from the same browser (two tabs, a retry): it gets a fresh access token and no new cookie, because the first response's cookie is the live one. Presented later, it is theft: the whole session ends, a
  `SecurityAlert` is written to the activity log, and the answer is `auth.token_reuse_detected` (afterwards `auth.session_ended`). Two requests spending the same token at the same instant are settled by the database's row version: exactly one wins and exactly one cookie is issued.
- **Lifetimes (*assumed*; every one is a setting).** Without "remember me" a session may idle for 8 hours and last at most 24. With it: a 30-day sliding window and at most 90 days. The plan named only the idle and sliding windows; the absolute maxima are an addition, so that a stolen cookie cannot be kept alive for ever.
- **Housekeeping.** Hourly, in small statements: change-feed entries older than a day, tokens spent more than two days ago, sessions ended more than thirty days ago. These are physical deletes of operational rows; the activity log is the durable record of who signed in and out.

**The cookie.** `erp_refresh`: HttpOnly, SameSite=Strict, path `/api/v1/auth` (sent to the authentication endpoints and nowhere else), Secure everywhere except a developer's machine (the Angular dev server is plain HTTP). A session cookie unless "remember me" was ticked. The refresh token is never in a response body.

**Cross-site requests.** The cookie-carrying endpoints (sign in, refresh, sign out) require the header `X-Erp-Client: web` and, when the browser sends an `Origin`, one from `Auth:AllowedOrigins`. A page on another site cannot add that header to a cross-site request without a CORS preflight that Identity does not answer.

**Passwords.** The framework's PBKDF2 hasher (210,000 iterations, per-user salt, upgraded at the next sign-in when the setting is raised) behind our own `IPasswordService`. Policy: 10 to 128 characters, not the username, not the current password; no composition rules (length, not symbols). The initial administrator must change theirs at first sign-in.

**Sign-in failure.** One answer, `auth.invalid_credentials`, for an unknown name, a wrong password, a locked account, a deactivated account and the system user; a decoy hash check makes the time the same. Five wrong passwords lock the account for fifteen minutes, during which even the right password fails; a success resets the count. Sign-in and refresh are rate-limited per client address.
A failed attempt is logged without its password, and the name typed is recorded only if it looks like a username (people put passwords in the name box).

**Changing the password** needs the current one (a wrong one counts toward the lockout, so a stolen token cannot guess it), ends every other session of the user and clears the *must change* flag. While the flag is set the person can only reach the endpoints marked `[AllowWhenPasswordChangeRequired]` (who am I, change the password, sign out); every other endpoint of every service answers
`auth.password_change_required`.

**Signing out** ends that one session, needs only the cookie (so it works with an expired access token), is safe to repeat, and clears the cookie.

## Consequences

Sign-in, refresh, sign-out and change-password are plain requests rather than transactional commands: the failure counters they update must be saved even when the answer is a refusal. The tests drive all of it through HTTP with a clock the test moves.
