# Security checklist

What the platform does about security, how each control is checked, and what to do before the first real user. Every row names the test that fails if the control stops working (`dotnet test --solution CompanyERP.slnx` runs them all; the
end-to-end ones need the running platform, [`runbook-local.md`](runbook-local.md)) or the command that shows it. The design behind each is in the decision records ([`adr/`](adr/)); the settings that matter in production are in
[`deployment.md`](deployment.md) and [`configuration.md`](configuration.md). Checked on 2026-12-10, at the end of Stage 9.

## 1. Who you are: sign-in, sessions and tokens ([`0018`](adr/0018-access-tokens-and-signing-keys.md), [`0019`](adr/0019-sessions-refresh-tokens-and-sign-in.md))

| Control | How it is checked |
|---|---|
| Passwords are stored as salted PBKDF2-HMAC-SHA512 hashes (210,000 iterations, raised over time and upgraded at the next sign-in), at least 10 and at most 128 characters, and never the username; a hash and a password never reach a log, an event or an entry of the activity log | Identity unit tests (`PasswordRules`, the hasher); `ActivitySecretsTests` remembers every password, hash, token and key of a run and scans every column of every stored entry for them |
| One generic answer for a wrong password and an unknown account; a lockout after 5 failures for 15 minutes; a sign-in rate limit per address (10 a minute) and a global one on the gateway | `AuthenticationLifecycleTests`, `GatewayTests` (the 429 and `Retry-After`) |
| An access token is a short-lived (10 minutes) ES256 token that carries only who and which session: no permission, no company, so a change never waits for it to expire. Only Identity holds the private key; the others fetch the public keys | `ForgedTokenTests` (a token signed with another key, an unsigned token, a changed claim, an expired one, another audience are all refused), `AuthenticationLifecycleTests` |
| A refresh token is an opaque 256-bit value kept only as a hash, in a cookie that is `HttpOnly`, `Secure` and `SameSite=Strict` on `/api/v1/auth` only; it is used once; showing a spent one again after a 10-second leeway ends the whole session and is logged | `AuthenticationLifecycleTests`; the cookie flags are the options in `RefreshCookie` |
| A request that carries the cookie must come from an allowed origin and carry `X-Erp-Client`; no other site can use it | `AuthenticationLifecycleTests` (a wrong origin and a missing header are refused) |
| Logging out, a password change, switching a person off or deleting them end their sessions at once (the revoked sessions travel in the security snapshot, so the token dies in seconds) | `AuthenticationLifecycleTests`, `UsersWriteTests`, `AuthorizationPropagationTests` |
| A failed sign-in for a name that belongs to no account logs only a fingerprint of the name, never the name: people type their password in that box | `AuthenticationActivityTests` |
| The access token lives in memory only in the browser; a feature never reads, stores or sends a credential and never calls `fetch` or `XMLHttpRequest` | `npm run lint` (restricted imports and templates), `interceptors.spec.ts`, `e2e/auth.e2e.ts` (a reload keeps the person signed in through the cookie) |

## 2. What you may do: authorization ([`0006`](adr/0006-authorization-model.md), [`0020`](adr/0020-the-permission-catalog-and-the-evaluator-as-built.md), [`0021`](adr/0021-propagating-permission-changes.md), [`0032`](adr/0032-permission-management-as-built.md))

| Control | How it is checked |
|---|---|
| Every endpoint declares its access rule, or the build fails; an endpoint that declares nothing is refused at run time; the permissions an endpoint asks for are in the catalog; the internal surface is exactly the controllers routed under `internal/`, marked on the controller | `CompanyERP.Architecture.Tests` `SecurityRules` (`Every_endpoint_declares_its_access_rule`, `Every_permission_a_controller_asks_for_is_in_the_catalog`, `The_internal_surface_is_exactly_the_controllers_routed_under_internal`) |
| One pure function decides: an explicit denial, then an explicit grant, then a role, then no; the same function makes the effective view the screens show | `PermissionEvaluator` unit tests (the plan's precedence table), `Permissions/*` integration tests (the allowed set equals the person's permission list in the snapshot) |
| A change of rights reaches every service within seconds and a session that is already open without signing in again; a service that cannot hear Identity refuses instead of trusting what it remembers | `AuthorizationPropagationTests`, `e2e/permissions.e2e.ts` |
| Nobody grants what they do not hold (`reopen-locked` included), changes a role that grants more than they hold, lifts a denial placed on themselves, locks themselves out of managing access, or leaves the platform without somebody able to administer; the System Administrator role and the system identity cannot be changed | `UsersSafeguardsTests`, `Permissions/*` integration tests, `FinancialPermissionsTests` |
| The interface hides what a person cannot do and the API refuses it anyway | every endpoint test has a 401 and a 403 row; `e2e/permissions.e2e.ts` |

## 3. Where you may work: companies and branches ([`0016`](adr/0016-working-context.md), [`0026`](adr/0026-where-a-person-may-work.md), [`0027`](adr/0027-identitys-copy-of-companies-and-branches.md))

| Control | How it is checked |
|---|---|
| Company, branch and period reach the backend only in headers, validated against the person's scope on every request; a forged or foreign one is refused with a stable code | `ScopedEndpointsTests` finds every company-scoped endpoint from the routing table and calls each with a company or branch the person was not given, with none, and with a malformed one; `OrgContextMiddlewareTests`; `e2e/working-context.e2e.ts` |
| A table that belongs to a company, a branch or a period derives from the base entity that filters its reads and stamps and guards its writes; nothing binds `CompanyId`, `BranchId` or `FinancialPeriodId` from a request | `ScopeRules` and `PersistenceConventionRules` (architecture), `OrgScopeTests`, `ScopeColumnConventionTests`, `PeriodGuardTests` |
| A transaction posts only to an Open period, and a close waits for a posting in flight | `FinancialPeriodsPostingGuardTests`, `FinancialOverlapRaceTests` (two real connections racing) |

## 4. The activity log ([`0004`](adr/0004-audit-columns-and-soft-delete.md), [`0033`](adr/0033-activity-log-queries-and-delivery-as-built.md))

| Control | How it is checked |
|---|---|
| The log cannot be changed: the application role can only insert and read, a trigger refuses UPDATE, DELETE and TRUNCATE for everyone including the owner role | `ActivityLogImmutabilityTests` proves the privilege and the trigger separately; `PrivilegeTests` |
| No secret reaches it | `ActivitySecretsTests` (30 secrets of the run, every kind of change, every column of every row, and a control that proves the scan can find a planted secret) |
| A person reads only the entries of the companies and branches they have; what is outside is "not found", never "forbidden" | `ActivityLogScopeTests`, `ActivityLogAccessTests` |
| An event is never lost when the Audit service is down (the same transaction writes it to an outbox) and never twice when it comes back | `ActivityPipelineTests`, `DeliveryHardeningTests`; shown on the real platform by stopping the Audit service, making a change and starting it again |

## 5. The browser and the wire

| Control | How it is checked |
|---|---|
| HTTPS everywhere; HSTS in production; the gateway redirects HTTP to HTTPS; the services' internal ports are loopback only and their `/internal/**` endpoints need an internal API key (two at once, so a key can be changed) | `GatewayTests`, `ServiceSmokeTests`, the internal-endpoint rules; deployment: [`deployment.md`](deployment.md) (firewall the public and internal ports) |
| Every response carries `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Cross-Origin-Resource-Policy: same-origin` and a restrictive `Permissions-Policy`; API responses are `Cache-Control: no-store` | `GatewayTests`, `GatewaySpaTests`; `curl -skI https://localhost:7100/` |
| The application is sent with a content security policy that allows scripts only from itself (no inline script, no `eval`), no plugins (an object may only be a `blob:` address the page made itself, which is how a printed PDF is shown: [`0052`](adr/0052-the-application-may-show-a-blob-pdf-so-that-a-printed-list-can-be-read-and-printed.md)), no framing, connections and everything else only to its own origin; the page is never cached and the scripts and styles are named by their content | `GatewaySpaTests`, and `e2e/csp.e2e.ts`, which has the policy enforced in a real browser against the production build and fails on anything it blocks (and proves an injected script does not run) |
| Pictures uploaded for the sign-in page are judged by their bytes, never their name or declared type; only PNG, JPEG and WebP; stored under a random name outside any web root; served unchanged with `nosniff` and a policy that allows nothing | `MediaUploadTests` (real files and hostile ones: a script named `.png`, a truncated file, a bad checksum, a pixel bomb, animation, a polyglot), `FileMediaStoreTests`, `PublicMediaTests` |
| Customer files are private: judged by their bytes (macro files refused), random name outside any web root, read only through a customer the person may see, sent as a download with `nosniff`. They are not virus-scanned | `CustomerFilesTests` |
| The documents of an RFQ's bid are private like the customer's files, and separate from them: judged by their bytes (macro files refused), random name outside any web root, read only through their RFQ by someone who may see it, sent as a download with `nosniff`; a principal's documents only by someone who holds the right to them, under a name made of the RFQ's number and the document's type, never named by the file they were uploaded as (no supplier is named). The additional documents of the Technical details and Bidder ICV tabs are bid documents like the fixed ones (same rules, same route, RFQ View to read and RFQ Edit to change), never a principal's: a kind is fixed when the file is uploaded and cannot be named as another. A .zip is taken only for them, and only when every file in it is itself a kind that is taken: no encrypted file, no archive within it, no name that leaves its folder (a folder's name is judged like a file's, and a folder that carries bytes is a file in disguise), at most 200 files and 400 entries (a list of more than 10,000 is refused before it is read) and 100 MB unpacked, each file read into a buffer of the size it is counted at; what macOS adds (`__MACOSX/._name`, `.DS_Store`) only when it is under 1 MiB and has the shape of what it says it is. The extension of a bid document is the one its bytes call for. A PDF or a picture of them may be shown from memory in a tab of the application ([`0052`](adr/0052-the-application-may-show-a-blob-pdf-so-that-a-printed-list-can-be-read-and-printed.md) allows it). They are not virus-scanned | `RfqBidTests`, `DocumentInspectorArchiveTests` |
| Settings are validated by the server against a fixed registry: no raw CSS, no free-text font, no external address; a colour that cannot be read is never painted | `PreferenceRegistryTests`, `AppearanceTests`, `contrast.spec.ts`; `npm run test:tools` audits the tokens for WCAG AA in both themes |
| No injection: queries are parameterised (EF Core), the parameterless `IgnoreQueryFilters()` and raw SQL on scoped entities are banned by an analyzer, the user's search text is escaped before it is used in a pattern | the build (the banned-API analyzer), `ListSupportTests`, the list endpoint tests |

## 6. Data and secrets

| Control | How it is checked |
|---|---|
| Services connect as their own least-privilege role and never migrate themselves; only the migrator holds an owner credential | `PrivilegeTests`, `SchemaConventionTests`; `scripts/db/bootstrap.sql` |
| Every table has the eight audit columns and soft delete; nothing is physically deleted except operational rows that are purged by design | `SchemaConventionTests` |
| No secret in the repository; secrets are user-secrets or environment variables; Angular receives none | `git grep -nIE 'BEGIN [A-Z ]*PRIVATE KEY|Password=[^;" ]{4,}'` finds nothing; `docs/configuration.md` lists every key |
| Time comes from an injected clock, never the machine's; everything is stored in UTC | the build (the banned-API analyzer) |
| A mail server a person names is connected to by this server, so it is kept to mail servers: a name or address on the public internet (not loopback, private, link-local, carrier-grade NAT, multicast or reserved; numbers in any form judged as the address they are), on port 25, 587 or 2525, over a secure connection, judged when saved and again, with the name looked up, just before connecting; a saved password goes only where it was given for ([`0054`](adr/0054-a-person-may-send-through-a-mail-server-of-their-own-and-finds-their-mail-in-operations-too.md)) | `OwnMailServerTests`, `MyMailAccountTests` (the refusals, the password that moves) |
| A person's mailbox password is encrypted (the server's data-protection keys), never leaves Identity and never reaches the activity log; an emailed confirmation code is kept only as a hash, lasts 15 minutes and gives five tries; mail is sent as a person only through Identity's internal endpoint, once per request id, and a mail server's words are shown without any address ([`0048`](adr/0048-mail-is-sent-as-the-signed-in-person-with-their-own-mail-account.md)) | `MyMailAccountTests` (a stale form, a wrong code five times, a repeat that sends nothing, a refusal without the address, the internal port and key), `UserMailTests`, `ActivitySecretsTests` (the mailbox password) |
| A supplier is shown by its ID only in an RFQ: no answer, list, file name, log entry or notification carries its name, e-mail address, telephone number or contacts; the sheet it receives has no field for the customer, and wording that names the customer needs the person's yes | `RfqEnquiriesTests` (the plan, the log entries, the mail, both sheets and their file names are searched for the names and addresses made up for the test), `EnquirySheetWriterTests` (the sheet's own fields) ([`0049`](adr/0049-an-rfq-is-sent-to-its-suppliers-as-one-enquiry-each-by-id-only.md)) |
| **The customer's document leaves the server for one purpose only**: the AI reader, when a key is configured and no built-in reader knows the layout. A PDF is sent as a document, a workbook as the text of its cells, to the AI service named by `RfqAi:ApiKey`; the model is given no tools; its answer is data, judged against the file's own text and always marked to be checked; supplier data never goes. With no key nothing is ever sent | `RfqImportsAiTests` (without a key nothing is seen by the reader; a built-in layout is never sent; a failed or unusable answer ends in words), `AiAnswerReaderTests`; the key is a secret like any other ([`0051`](adr/0051-an-ai-reader-reads-files-no-built-in-reader-knows-and-nothing-is-relied-on-unchecked.md)) |
| A printed list or an exported file is the list's own query (the same filter, search, sort and reach over branches), needs the page's `export` or `print` right, and is refused above `Exports:MaxRows` rather than cut; a document shown in the browser says only `frame-ancestors 'none'` | `ListExportTests` ([`0050`](adr/0050-lists-and-documents-are-printed-and-exported-from-the-lists-own-query.md)) |

## 7. Supply chain

| Check | Result (2026-12-10) |
|---|---|
| `cd company-erp-ui && npm audit --omit=dev` (what ships to the browser) | 0 vulnerabilities. `npm audit` also lists 7 moderate findings in development tooling (the linter's own dependencies): they never reach a user |
| `cd CompanyERP && dotnet list CompanyERP.slnx package --vulnerable --include-transitive` | One high advisory (a denial of service in `Microsoft.Bcl.Cryptography` 10.0.2, reached through other packages), fixed by pinning it to 10.0.16 in `Directory.Packages.props`; none left |
| The runtime | The advisory above also affects the shared .NET runtime up to 10.0.15: **run on ASP.NET Core 10.0.16 or later** (the developer machine this was built on has 10.0.15: update it with the .NET installer) |
| Versions are pinned and locked | `Directory.Packages.props` (Microsoft packages on the 10.0.x line), `packages.lock.json` per project, `package-lock.json` |
| The packages of the RFQ work, licences read on NuGet when they were added | ExcelDataReader (MIT), PdfPig (Apache-2.0), DocumentFormat.OpenXml (MIT), **PDFsharp-MigraDoc 6.2.4 (MIT; 6.5.0 and later are AGPL-3.0, so the version is pinned and must not be raised)**, Anthropic (Apache-2.0), the Noto Sans fonts (SIL OFL 1.1). `System.Security.Cryptography.Pkcs` is raised to 10.0.16 because PDFsharp asks for a version with known vulnerabilities |

## 8. Before the first real user

- [ ] Run the whole suite on the release build: `scripts/test-all.sh`, then `E2E_PRODUCTION=1 E2E_BASE_URL=https://localhost:7100 npm run e2e` against the production build served by the gateway.
- [ ] A real certificate on the gateway (or the proxy), `ASPNETCORE_ENVIRONMENT=Production`, `Auth__AllowedOrigins__0` set to the public origin, `AllowedHosts` set, `Spa__Root` set (a Production gateway refuses to start if it is wrong).
- [ ] PostgreSQL enforces `scram-sha-256`; the database passwords are new and in the secret store; the migrator's owner credentials are used by nothing else.
- [ ] The initial administrator signs in, changes the password, and `Bootstrap__AdminPassword` is removed from the environment.
- [ ] The services' public ports and all internal ports are firewalled to the platform; `/health/**` is the only thing a monitor needs from outside, through the gateway.
- [ ] A new signing key and new internal API keys are made for this installation (never the development ones); a restore from backup has been practised once.
- [ ] Run the two audits in section 7 again on the day.

## 9. Known limits and decisions

- **Styles may be inline** in the content security policy (`style-src 'self' 'unsafe-inline'`): Angular adds each component's styles to the page as it is first used. A policy with a nonce per response would need the page to be made for every request; it is not worth the cost while no script can be injected, because a style cannot run code. Scripts are strict.
- **No second factor.** A forgotten password is reset by an emailed link ([`0039`](adr/0039-a-forgotten-password-is-reset-by-an-emailed-link.md)) or by an administrator, so a person's mailbox protects their account. A second factor needs an authenticator provider, which the client has not chosen (plan, section 13).
- **A mail server a person names is looked up twice.** The name is judged just before the connection, and `System.Net.Mail.SmtpClient` looks it up again to connect, so a name whose answer changes in between (DNS rebinding) is not caught; it could then reach only port 25, 587 or 2525, and what comes back is shown without any address ([`0054`](adr/0054-a-person-may-send-through-a-mail-server-of-their-own-and-finds-their-mail-in-operations-too.md)). A mail client that connects to the address it was given (MailKit) would close it.
- **The rate limit is per address.** Behind a proxy it counts the proxy unless the proxy is listed in `ForwardedHeaders__KnownProxies`, so the real client address is used.
- **Uploaded pictures are not re-encoded** (no approved image library): they are validated strictly and served unchanged, so a picture keeps whatever metadata it had ([`0034`](adr/0034-personalization-as-built.md)).
- **No penetration test has been done.** Everything above is checked by the platform's own tests; an independent test before a public launch is advisable.
