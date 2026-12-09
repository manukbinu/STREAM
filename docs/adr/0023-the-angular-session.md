# 0023. The Angular session: an access token in memory, one refresh at a time, every tab in step

Status: Accepted (2026-12-09). Built in Stage 4. Builds on [0018](0018-access-tokens-and-signing-keys.md) and [0019](0019-sessions-refresh-tokens-and-sign-in.md), which define the tokens, the cookie and the endpoints this is the browser half of.

## Context

The server issues a ten-minute access token that carries only a user id and a session id, and an opaque refresh token in an HttpOnly, `SameSite=Strict` cookie scoped to `/api/v1/auth`. The refresh token rotates on every use, and presenting a used one outside a ten-second leeway ends the whole
session as theft. A browser can have several tabs of the application open, sharing one cookie. The application must survive a reload without flashing the sign-in page, must never make two tabs look like a thief, and must not keep an idle session alive.

## Decision

- **The access token lives in memory only** (`AuthService`), never in `localStorage`, `sessionStorage` or a cookie a script could read. Nothing in the page's storage can sign anyone in. The only thing kept is a *hint* (`erp.session = 1`) that a refresh cookie may exist,
  so that a visit to the sign-in page makes no call that is bound to fail, and a reload makes exactly one.
- **A reload restores the session** before the first page is chosen: an app initializer calls `/auth/refresh` if there is a hint. It waits at most ten seconds, so an unreachable server cannot hang the start. A refusal means "signed out" (quietly, if there was simply no cookie);
  an unreachable server leaves the person signed out without discarding the hint.
- **Refresh is on use, not on a timer.** `authInterceptor` renews a token that will expire within 30 seconds before a call is sent, and repeats a call once after a 401. A timer would renew forever in a tab nobody is using and defeat the server's idle timeout; renewing on use means a session
  is exactly as alive as the person's activity. The expiry is measured from the moment the answer arrived plus `expiresInSeconds`, not from the server's clock, so a wrong clock cannot cause a refresh loop.
- **One refresh at a time**, in the tab (a shared promise: all the calls that fail together share one refresh and are all repeated) and across tabs (`navigator.locks`, where the browser has it). The server's leeway covers the rest.
- **The tabs tell each other.** A `BroadcastChannel` (`AUTH_CHANNEL`, replaceable in tests) carries `signed-in` and `signed-out`. Signing out in one tab signs out all, without another call to the server. A tab on the sign-in page takes up a session that another tab opened. If another tab signs in as a *different* user the shared cookie now belongs to
  them, so a tab still showing the first user ends its session rather than show one person's data on another's credentials; a refresh that answers with a different user does the same.
- **Sign-out always signs out.** It asks the server (five seconds at most), then forgets the session in the tab and tells the others, whatever the server answered.
- **Every failure is an `ApiError`** (`status`, stable `code`, a message fit to show, `fieldErrors`, `correlationId`, `retryAfterSeconds`). The outer interceptor adds a correlation id and the `X-Erp-Client: web` header the cookie endpoints require, the working-context headers (everything but authentication, `me`,
  public and the person's own preferences), and turns every failed call into one. It also reads `X-Authz-Version` from every response, success or refusal: a newer number means a role changed while the person was working, so permissions and the menu are fetched again, at most once a second.
- **`SessionRouter` moves the person**; `AuthService` never navigates. A session that ends goes to the sign-in page with the page the person was on as `returnUrl` (nothing when they chose to sign out), and a required password change goes to the new-password page, with open modals closed first. Guards only run on navigation; this
  is what moves someone who is already on a page. `returnUrl` is read from the address bar, so it is untrusted: only a path inside the application is followed (`safeReturnUrl`).
- **The sign-in page watches the session instead of navigating** after `signIn`, which also covers a sign-in from another tab.
- **Results, not exceptions:** `signIn` and `changePassword` return `{ ok, ... }`; the pages show the server's own message (always "the username or password is incorrect" for a bad sign-in, so the page cannot say which was wrong).

## Consequences

A stolen script cannot read a credential. A reload is one call. Two tabs, or a retried request, never look like theft, and a session that nobody uses ends on the server's clock. The price is that a tab left in the background learns that its session ended at its next call, not at the moment it ended,
and that `BroadcastChannel` and `navigator.locks` are what make several tabs polite; in a browser without them each tab still works, and the server's leeway is the safety net.
