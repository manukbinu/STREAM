# Architecture

This describes what exists after **Stage 2**, and the shape the later stages fill in. The full plan is `implementation-plan.md`; the reasons
behind each choice are in `adr/`.

## The system

```
Browser (Angular 22)
   |  /api/v1/**        access token in the Authorization header; refresh token in an HttpOnly cookie
   v
Gateway (YARP, :7100)   the only public entry point
   |-- /api/v1/auth, /me, /administration/{users,roles,permissions}    --> Identity        :7101
   |-- /api/v1/administration/{companies,branches}, /settings, /public --> Administration  :7102
   |-- /api/v1/administration/activity-logs                           --> Audit           :7103
   |-- /api/v1/system/{identity,administration,audit}/**              --> the named service (diagnostics)
   '-- /api/v1/system/status, /health/*                               answered by the gateway itself

Service-to-service traffic uses a separate loopback-only port per service (:7201 to :7203) with an internal API key.

Databases:  mainDB (schemas identity, administration)   activitylog (schema activity)     see database.md
```

| Process | Responsibility |
|---|---|
| **Gateway** | Routing, TLS, rate limiting, security headers, correlation ids. Knows no business logic. |
| **Identity** | Users, credentials, sessions, roles, the permission catalog and evaluator, signing keys. Needs no other service to log a user in. |
| **Administration** | Companies, branches, settings, appearance and personalization. |
| **Audit** | Receives and serves the activity log from its own database. |

Public URLs are grouped by **module**, not by service, so an endpoint can move between services without the Angular app noticing.

## Inside a service (Clean Architecture)

| Project | Contains | May reference |
|---|---|---|
| `*.Domain` | Entities, value objects, domain rules and exceptions | `SharedKernel` only |
| `*.Application` | Commands, queries, handlers, validators, DTOs | its Domain, `Common.Application`, `SharedKernel`, `Contracts` |
| `*.Infrastructure` | EF Core, outbox, technical services | its Application, `Common.Infrastructure` |
| `*.API` | Controllers, wiring, middleware, OpenAPI | Application, Infrastructure, `Common.Web`, `Observability` |

`CompanyERP.Architecture.Tests` reads the project files and fails the build when a reference breaks these rules, including between services.

## Building blocks

| Project | What it gives every service |
|---|---|
| `SharedKernel` | `Result<T>` and `Error`, paging types, `DomainException`, `ICurrentUser`, the system identity, `AuditableEntity` and the company, branch and financial period base entities, the three-state `OrgContext` with the user's branch access, the posting rules of a financial period, `IActivityRecorder` |
| `Contracts` | Header names, service names, internal path prefixes, the activity event contract. Records and constants only. |
| `Common.Application` | `IHandler<,>`, validation, transaction, posting-guard and logging decorators, one-line registration |
| `Common.Infrastructure` | `ErpDbContext` (the eight audit columns, soft delete, ids, `xmin` concurrency, company/branch filters, the scope columns and their composite keys), the save interceptor (org write guard, audit stamping, the financial period guard, activity capture), the transactional outbox and its dispatcher, migration helpers |
| `Common.Web` | Error contract, correlation id, security headers, forwarded headers, internal-endpoint guard, health, OpenAPI, API versioning, `ErpControllerBase` |
| `Observability` | Serilog setup and request logging |

## A request, end to end

1. **Gateway:** rate limit, security headers, a correlation id is created (or a well-formed incoming one kept), YARP forwards to the owning service
   and adds `X-Forwarded-*`.
2. **Service pipeline:** forwarded headers (trusted from loopback and configured proxies only), correlation id, exception handler, status-code pages,
   security headers, request log, internal-surface guard, routing, authentication (the access token, then the user's security snapshot), the permissions version header, authorization (the rule the endpoint declares), **the working context**
   (the company and branch headers checked against the snapshot's scope, and made the request's organizational context: [0026](adr/0026-where-a-person-may-work.md)), controller.
3. **Controller:** calls one handler. Validation and logging wrap it. The handler returns a `Result`.
4. **Response:** success is the resource (or a `PagedResult<T>` for lists). Failure is an RFC 9457 problem document.

### The error contract

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "code": "validation_failed",
  "errors": { "name": ["Name is required."], "address.postalCode": ["Postal code is required."] },
  "traceId": "00-...",
  "correlationId": "7f3a..."
}
```

`code` is stable and machine-readable (the Angular app switches on it). `errors` keys are camelCase paths that match Angular form control names, and `""`
means a form-level error. Unexpected failures return a generic message plus the correlation id; stack traces and framework wording never leave the server.

## Public and internal surfaces

A service listens on two ports. Requests are classified by the port they arrive on, not by headers a client could forge:

- `/health/**` and `/internal/**` exist only on the loopback internal port; `/internal/**` also needs `X-Internal-Api-Key` (two keys may be active, for rotation).
- The internal port serves nothing else. The gateway has no route to `/internal/**`.

### What the services ask of each other

Services call each other only over the internal port, with the internal key, and only for what the caller cannot know itself: Identity for the security snapshot, the change feed and the list of roles (`/internal/v1/security/*`, `/internal/v1/roles`), and **to send an email** as the organization or as a person (`POST /internal/v1/mail/send`, with a request id that makes a repeat harmless: [`adr/0048`](adr/0048-mail-is-sent-as-the-signed-in-person-with-their-own-mail-account.md)) **and to read the organization's mailbox** (`/internal/v1/mail/organization`: Identity holds the secret, and hands on only the mails that concern an RFQ: [`adr/0066`](adr/0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md)). The RFQ work (Operations > Activity, in the Administration service) uses the second: an enquiry to a supplier is made and kept by Administration ([`adr/0049`](adr/0049-an-rfq-is-sent-to-its-suppliers-as-one-enquiry-each-by-id-only.md)) and sent by Identity from the organization's mailbox; what suppliers answer there is read by a worker in Administration every two minutes and becomes a supplier quotation ([`adr/0067`](adr/0067-a-supplier-quotation-holds-what-one-supplier-answered-to-one-rfq-version-by-version.md)); the sheets it carries, and every printed list ([`adr/0050`](adr/0050-lists-and-documents-are-printed-and-exported-from-the-lists-own-query.md)), are written by one pair of writers (Excel and PDF) in Administration's Infrastructure. A customer's file that no built-in reader knows can be read by an AI service when a key is configured, off the request, by a worker with a lease ([`adr/0051`](adr/0051-an-ai-reader-reads-files-no-built-in-reader-knows-and-nothing-is-relied-on-unchecked.md)); that is the one place a customer's document leaves the server.

## Authentication and authorization

Identity signs people in and decides what they may do; every other service only enforces. The details and the reasons are in [0018](adr/0018-access-tokens-and-signing-keys.md) to [0021](adr/0021-propagating-permission-changes.md).

```
sign in  -->  Identity: checks the password, opens a session, returns
              an access token (10 min, ES256 JWT: user id + session id)  and  a refresh cookie (HttpOnly, rotating)

any request  -->  service: verifies the token against Identity's published public keys
                          fetches the user's security snapshot (cached, kept fresh by the change feed)
                          refuses if the account is off or the session ended
                          checks the endpoint's declared rule:  [HasPermission] / [Authorize] / [AllowAnonymous] / [InternalEndpoint]
                          nothing declared  -->  refused

a change in Identity (role, grant, deny, switch off, sign out)  -->  authz_changes row, same transaction
every service polls the feed every 2 s  -->  drops that user's snapshot  -->  the next request sees the change
Identity unreachable for 3 min  -->  services answer 503 rather than trust what they remember
```

**Where** a person may work is the other half of the decision, and it travels the same way: the snapshot also lists the companies and branches the person may use (`OrgScope`), and every service checks the `X-Company-Id` and `X-Branch-Id` headers against it
before a handler runs ([0026](adr/0026-where-a-person-may-work.md)). Identity builds the scope from its assignments and from its own copy of the companies and branches, which Administration keeps current through the outbox ([0027](adr/0027-identitys-copy-of-companies-and-branches.md)).

Tokens carry no permissions, so a change never waits for a token to expire. The permission catalog is described once per module, in code (`Contracts/Authorization`), and stored as data; one pure function evaluates it. Failures are problem documents with a stable `auth.*` code,
which the Angular app switches on (the list is in [0019](adr/0019-sessions-refresh-tokens-and-sign-in.md) and [0021](adr/0021-propagating-permission-changes.md)).

## Data and the activity log

Each service owns one schema and reaches it through its own least-privilege role. A change to an entity writes the entity row **and** an activity event to the service's outbox in one transaction; a background dispatcher delivers events
to the Audit service's internal endpoint, which stores them in the separate `activitylog` database. If the Audit service is down, business carries on and nothing is lost. The full picture, the privileges and the tests that prove each claim are in
[`database.md`](database.md).

## The front end

Angular 22, standalone, zoneless, signals. Everything visual comes from one place:

```
src/app/theme/    design tokens (3 tiers) and the theme engine           @erp/theme
src/app/shared/   the component library: every reusable erp-* component  @erp/ui
src/app/core/     the session, permissions, the menu, the working context, HTTP   @erp/core
src/app/layout/   the shell, the working-context bar, the appearance sync        @erp/layout
src/app/features/ screens; never import each other
```

The browser holds the access token in memory only and renews it when the application is used; tabs of one browser tell each other about sign-in and sign-out ([0023](adr/0023-the-angular-session.md)). The menu is built by the server from what the person may open, a person's own theme and text size are kept on the server and applied by the theme engine
([0024](adr/0024-the-menu-preferences-and-appearance.md)), and what runs before the first page is kept out of the component library so the first load stays small ([0025](adr/0025-keeping-the-first-load-small.md)).

A component reads design tokens and never contains a colour, size or shadow of its own, so the theme engine can restyle the whole interface by setting `data-theme`, `data-density` and a few custom properties on `<html>`.
Lint enforces the rules. The living reference is the UI kit at `/dev/ui-kit` (development builds only). How it works, and how to add a component: [`ui-library.md`](ui-library.md).

## What is not built yet

| Stage | Adds |
|---|---|
| 5 to 9 | Administration module, RBAC screens, activity log screen, full personalization, hardening and the client demo |
