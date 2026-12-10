# 0035. The gateway serves the application: one origin, a policy that allows scripts only from itself, and files that are never stale

Status: Accepted (2026-12-10). Built in Stage 9. Builds on [0019](0019-sessions-refresh-tokens-and-sign-in.md), [0023](0023-the-angular-session.md) and [0025](0025-keeping-the-first-load-small.md).

## Context

The plan says the gateway serves the built Angular application in production, and the session design depends on it: the cookie that renews a session is `SameSite=Strict` and the API refuses a request that carries it from any origin but the application's own. Until Stage 9 only the development setup (the Angular dev server proxying `/api` to the gateway) existed, so a deployment had nothing to put in front of the browser except a web server of its own to configure. The
page a browser loads is also where a content security policy matters most: it is the one place an injected script would run.

## Decision

- **The gateway serves the build when `Spa:Root` names it.** The page is `index.html`; every address that is not a file and not the platform's (`/api`, `/health`, `/internal`, `/swagger`) is answered with the page, so a reload or a link to `/administration/users` works; a missing file with an extension is 404 and so is anything of the platform's own (a missing script must not come back as a page); only `GET` and `HEAD` are answered; a path
  that climbs out of the folder gets nothing of it; a folder is not listed. In Production a gateway whose `Spa:Root` is not a build refuses to start, because an application nobody can open is a mistake to hear of at once. With no `Spa:Root` (development) the gateway serves nothing and the dev server does.
- **Files are cached by what they are.** The build names its scripts and styles by their content, so they may be kept for a year and never change under a name; the page and the few files that keep their names (the theme boot script, the icon) must be asked for again every time, so no browser keeps a build that names files that are gone.
  The files are served before the rate limiter: loading the application takes dozens of requests, and a limit is for the API.
- **Scripts only from the application, nothing inline.** The page is sent with `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`. For that to hold the production build does not inline critical styles (the tool that does adds an inline script and an inline style), and the theme is applied by an
  external script. Styles may be inline because Angular adds each component's styles to the page as it is first used, and a style cannot run code; a nonce per response would need the page to be made for every request and is not worth its cost while no script can be injected. Pictures may be `data:` or `blob:` addresses the page made itself (the upload control previews the file that was chosen); nothing is loaded from another origin.
- **The policy is tested where it matters.** `GatewaySpaTests` proves the serving, the cache rules and the refusals; `e2e/csp.e2e.ts` has the policy enforced in a real browser against the production build, walks the screens that draw the most, changes the theme, and fails on anything the browser blocks (and proves an injected script does not run). The rest of the end-to-end suite runs the same build with the policy bypassed, because the accessibility checks
  put a script in the page.

## Consequences

A deployment is the gateway, the three services, two databases and a folder: no web server to configure, and one origin for the application and the API. The cost is that the gateway also answers for static files (cheap, and before the limiter), and that a change to what the application loads (a font host, an analytics script) is a change to the policy, which is the point. Behind a reverse proxy the proxy may serve the files itself instead:
the platform does not mind, as long as the page and the API arrive from the same origin ([`deployment.md`](../deployment.md)).
