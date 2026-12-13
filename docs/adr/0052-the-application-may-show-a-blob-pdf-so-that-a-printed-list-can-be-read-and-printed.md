# 0052. The application may show a blob PDF, so that a printed list can be read and printed

Status: Accepted (2026-12-13). Narrows one detail of [`0035`](0035-the-gateway-serves-the-application.md): `object-src 'none'` becomes `object-src blob:`.

## Decision

**Print is a PDF the application fetches with its own session and opens in a new tab as a `blob:` address** (ADR 0050). A browser shows such a PDF with its own viewer, which is an object of the new tab, and a blob address inherits the content security policy of the page that made it; with `object-src 'none'` a browser that uses a plugin for PDFs (Chrome, Edge) refuses to show it. So the policy the gateway sends with the application says `object-src blob:`, and nothing else about it changes: scripts still only from the application itself (no inline script, no `eval`), connections and everything else only to its own origin, no framing, no base address, no form posted anywhere else.

**What this lets in, and what it does not.** An object (an `<object>` or `<embed>`) may now be loaded from a `blob:` address, and only from one the page itself made (an address is unguessable and lives only in the tab that made it). No script can come in through it (`script-src` is unchanged and a PDF is not run as script by the viewer), and no outside host is allowed: a page cannot point an object at a server. The API's own answers keep `default-src 'none'`, except a document that is to be shown, which says only `frame-ancestors 'none'` (ADR 0050).

**Why not something else.** A one-time print link (the server keeps the PDF for a minute under a random name and the tab opens it by address) keeps `object-src 'none'` but needs an unauthenticated endpoint, a store for the file and a token, which is more surface than the one word it saves; downloading the PDF and printing it from the person's own viewer is the fallback when a browser blocks the new tab, and the screens say so.

## Consequences

`GatewaySpaTests` asserts `object-src blob:` and that `'none'`, `'self'` and `*` are not there. The check that a browser really shows the PDF is made against the production build (`docs/deployment.md`, `E2E_PRODUCTION=1`).
