# Configuration

## Environments

Every process reads `appsettings.json`, then `appsettings.{Environment}.json`, then user-secrets (Development only), then environment variables.
Later sources win. The environment comes from `ASPNETCORE_ENVIRONMENT`.

| Environment | Used for | Notes |
|---|---|---|
| `Development` | Your machine | Debug logging, rolling log files, Swagger UI, the developer HTTPS certificate, the gateway accepts the services' developer certificate |
| `Testing` | Automated tests and a shared test server | Warning-level logging, Swagger UI on. The tests use the `*_test` databases |
| `Production` | The real server | No Swagger, no diagnostic endpoints, JSON logs, HSTS, a real certificate is required |

**Never put a secret in a committed file.** Locally, `scripts/db/setup-local.sh` stores every connection string and key in `dotnet user-secrets`, outside the repository; on a server, use environment
variables with `__` for nesting, for example `ConnectionStrings__Identity`. Angular receives no secrets and no connection strings.

## Settings

These apply to every backend service unless a column says otherwise.

| Key | Default | Meaning |
|---|---|---|
| `Kestrel:Endpoints:Public:Url` | `https://localhost:710x` (gateway `:7100`) | Where the process listens for HTTPS traffic from the gateway (or from browsers, for the gateway) |
| `Kestrel:Endpoints:Internal:Url` | `http://localhost:720x` (services only) | Loopback port for `/health/**` and `/internal/**` |
| `Kestrel:Endpoints:Public:Certificate` | none | Required in Production (`Path` and `Password`, or `Subject` and `Store`); Development uses the developer certificate |
| `Internal:Port` | `720x` (services) | Must equal the internal endpoint's port. The host refuses to start without it |
| `Internal:ApiKeys` | none | Up to two keys, 32 characters or longer. With none, every internal call is refused |
| `ForwardedHeaders:KnownProxies` | empty | Extra proxy IP addresses whose `X-Forwarded-*` headers are trusted. Loopback is always trusted |
| `SecurityHeaders:ContentSecurityPolicy` | `default-src 'none'; frame-ancestors 'none'` | Policy sent with every response |
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` (gateway `*`) | Accepted `Host` headers. Restrict the gateway's in Production |
| `Serilog:MinimumLevel` | `Information` | Standard Serilog configuration |
| `FileLogging:Enabled` / `Path` | `false` / `logs` | Rolling JSON file per service, 14 days kept. On in Development |

Gateway only:

| Key | Default | Meaning |
|---|---|---|
| `RateLimiting:Global:PermitLimit` / `WindowSeconds` | `600` / `60` | Requests per client IP per window. `/health/**` is exempt |
| `Downstream:Services:{name}:HealthUrl` | `http://localhost:720x/health/ready` | Readiness probes behind `/health/ready` and `/api/v1/system/status` |
| `ReverseProxy:Routes` / `Clusters` | see `appsettings.json` | YARP routing table and the address of each service |
| `ReverseProxy:Routes:administration-media-upload:MaxRequestBodySize` | 6291456 (6 MiB) | The upload route's own limit (a 5 MiB picture and the form); the service holds the same line. Other routes keep Kestrel's |
| `Spa:Root` | none | The folder the Angular build wrote (`dist/company-erp-ui/browser`). With it the gateway serves the application: the page (never cached), files named by their content (kept for a year), the application's own addresses answered with the page, 404 for anything of the platform's own or a missing file. A Production gateway refuses to start if it is set to a folder that is not a build |
| `Spa:ContentSecurityPolicy` | scripts only from the application; styles may be inline; everything from its own origin (a picture may also be a `data:` or `blob:` address the page made); no framing | Sent with the application's page and files (the API keeps `SecurityHeaders:ContentSecurityPolicy`) |
| `ReverseProxy:Clusters:{name}:HttpClient:DangerousAcceptAnyServerCertificate` | `true` in Development only | Lets the gateway call a service that uses the developer certificate. Never set elsewhere |

## Database and outbox settings (Stage 2)

Connection strings and keys are secrets: user-secrets in Development (written by `scripts/db/setup-local.sh`), environment variables elsewhere. Each process holds only what it needs.

| Key | Process | Meaning |
|---|---|---|
| `ConnectionStrings:Identity` | Identity | `mainDB` as `erp_identity_app` |
| `ConnectionStrings:Administration` | Administration | `mainDB` as `erp_administration_app` |
| `ConnectionStrings:Audit` | Audit | `activitylog` as `erp_activity_app` (insert and select only) |
| `ConnectionStrings:MainOwner`, `ConnectionStrings:ActivityOwner` | `DbMigrator` only | The owner roles that may change structure. Never given to a service. `--test` appends `_test` to the database names |
| `Internal:ApiKeys:0` | Audit | The key its internal endpoint accepts (at least 32 characters; a second key allows rotation) |
| `Outbox:Destinations:audit:ApiKey` | Identity, Administration | The same key, sent as `X-Internal-Api-Key` |
| `Outbox:Destinations:audit:BaseUrl` | Identity, Administration | The Audit service's internal address. Default `http://localhost:7203` (in `appsettings.json`) |
| `Outbox:Destinations:identity:ApiKey` | Administration | Identity's internal key, sent as `X-Internal-Api-Key` with every company and branch change (Stage 5, [`adr/0027`](adr/0027-identitys-copy-of-companies-and-branches.md)) |
| `Outbox:Destinations:identity:BaseUrl`, `:Path` | Administration | Identity's internal address and the path of its endpoint. Defaults `http://localhost:7201` and `/internal/v1/org-events` (in `appsettings.json`) |

Outbox behaviour, under `Outbox:` in Identity and Administration. The defaults are right for development; change them in an environment file or environment variables, not in code.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Runs the dispatcher. The automated tests turn it off and drive it by hand |
| `PollInterval` | 2 s | How often the dispatcher looks for work |
| `BatchSize` | 50 (200 in Administration's `appsettings.json`) | Events per request. Administration sends more, because loading an approved vendor list ([`adr/0058`](adr/0058-an-approved-vendor-list-is-loaded-from-excel-by-number-and-only-adds.md)) makes several thousand log entries at once; the Audit service takes 500 |
| `Lease` | 1 min | How long a claimed event is reserved; if the process dies mid-delivery it is retried after this |
| `MaxRejections` | 5 | Rejections after which an event is parked (kept, alerted on, re-queueable) |
| `RejectionBackoff` | 30 s | Wait after a rejection, multiplied by the rejections so far |
| `MaxOutageBackoff` | 60 s | Longest pause when the Audit service is unreachable (it doubles from 2 s). An outage never counts against an event |
| `LagWarningThreshold` | 5 min | Age of the oldest undelivered event beyond which health reports *Degraded* |
| `RetentionDays` | 14 | Delivered events are physically deleted after this |
| `Destinations:{name}:Path` / `Timeout` | `/internal/v1/activity-events` / 10 s | Where and how long to wait |
| `Destinations:{name}:Entities` | `company`, `branch` | Which organization entities a destination subscribes to (`company`, `branch`, `financial-year`, `financial-period`). Identity takes companies and branches only; a service that keeps a copy of years and periods adds them. Never set on the Audit destination |
| `StatusReportInterval` / `StatusCheckInterval` / `StatusTimeout` | 30 s / 5 s / 5 s | How often a service tells Audit its backlog, how often it looks for a material change, and how long a report may take (a report never delays a delivery). `Destinations:audit:StatusPath` is where it goes (`/internal/v1/source-status`) |

Startup validation: a missing or malformed value (`Internal:Port`, a key that is too short, a bad proxy address, a rate-limit of zero) stops the process
with a message naming the setting, rather than failing on the first request.

## Uploaded images (Stage 8)

| Key | Process | Meaning |
|---|---|---|
| `Media:StoragePath` | Administration | The folder uploaded pictures are kept in, one file each under a random 32-character name (mode 0600, folder 0700 on Unix), created if absent, never inside a web root. Relative to the service's folder when it is not absolute; `.run/media` in Development. With none, or one that cannot be used, an upload is refused (422 `media.storage_unavailable`) and everything else works. Back it up with the database |
| `Files:StoragePath` | Administration | The folder the private files are kept in (the pictures and documents of customers), stored the same careful way as the images but never served without a permission check. `.run/files` in Development. With none, an upload is refused (422 `customer_file.storage_unavailable`) and everything else works. Back it up with the database |

## Exchange rates (Administration)

The countries screen shows what one unit of each country's currency is worth in AED, and a price comparison converts suppliers' prices, and a cost sheet its charges, with the same rates
([`adr/0069`](adr/0069-a-price-comparison-selects-a-supplier-for-each-item-and-keeps-the-prices-it-was-completed-with.md), [`adr/0070`](adr/0070-a-cost-sheet-adds-charges-and-profit-to-the-selected-prices-and-is-approved-before-it-is-offered.md)). The Administration service reads the rates from a public
address, keeps them in memory for six hours and, if it cannot reach it, shows the last ones it had (or nothing after a restart). The request
carries no data of the installation. The server needs outbound HTTPS to that host.

| Setting | Default | Meaning |
|---|---|---|
| `ExchangeRates:Url` | `https://open.er-api.com/v6/latest/AED` | The source (ExchangeRate-API's open endpoint, updated daily; its terms ask that it be named, which the Countries screen, the price comparison and the cost sheet do). Empty switches the rates off: a price comparison and a cost sheet then ask a person to type each rate. |

## Authentication and authorization settings (Stage 3)

**Secrets** (user-secrets in Development, written by `scripts/db/setup-local.sh`; environment variables elsewhere):

| Key | Process | Meaning |
|---|---|---|
| `Jwt:SigningKeys:0:PrivateKeyPem` | Identity | An ECDSA P-256 private key in PEM form. The first key signs; later keys are retired keys that stay published. Environment variable form: `Jwt__SigningKeys__0__PrivateKeyPem` |
| `Internal:ApiKeys:0` | Identity | The key its internal endpoints (keys, snapshots, change feed) accept |
| `Identity:InternalApiKey` | Administration, Audit | The same value, sent to Identity |
| `Bootstrap:AdminPassword` | `DbMigrator` | The first administrator's initial password. Used once, when the account is created; the account must change it at first sign-in. Read it back with `dotnet user-secrets list --project CompanyERP/Tools/CompanyERP.DbMigrator` |

**Settings** (committed defaults are right for development):

| Key | Default | Process | Meaning |
|---|---|---|---|
| `Jwt:Issuer` / `Audience` | `company-erp` / `company-erp-api` | all | Must be the same everywhere |
| `Jwt:ClockSkewSeconds` | 30 | all | How far two clocks may differ before a token is refused |
| `Identity:BaseUrl` | `http://localhost:7201` | Administration, Audit | Identity's internal address |
| `Identity:ChangePollInterval` | 2 s | Administration, Audit | How often the change feed is polled |
| `Identity:SnapshotTtl` | 5 min | Administration, Audit | The longest a cached snapshot is used (a safety net) |
| `Identity:FailClosedAfter` | 3 min | Administration, Audit | Silence from the feed after which requests are refused (503) instead of trusting what is remembered |
| `Identity:RequestTimeout` | 5 s | Administration, Audit | Per request to Identity |
| `Auth:AccessTokenLifetime` | 10 min | Identity | |
| `Auth:SessionIdleTimeout` / `SessionAbsoluteLifetime` | 8 h / 24 h | Identity | Without "remember me" |
| `Auth:RememberMeWindow` / `RememberMeAbsoluteLifetime` | 30 d / 90 d | Identity | With "remember me" |
| `Auth:RefreshReuseLeeway` | 10 s | Identity | A spent refresh token shown again within this long is a duplicate request; later it is theft and ends the session |
| `Auth:MaxFailedLogins` / `LockoutDuration` | 5 / 15 min | Identity | |
| `Auth:MinimumPasswordLength` / `MaximumPasswordLength` | 10 / 128 | Identity | |
| `Auth:PasswordHashIterations` | 210000 | Identity | Raise over time; older hashes are upgraded at the next sign-in |
| `Auth:AllowedOrigins` | `http://localhost:4200`, `https://localhost:7100` | Identity | Origins the web application is served from; the cookie-carrying requests from any other are refused |
| `Auth:Cookie:Name` / `Secure` / `Path` | `erp_refresh` / `true` / `/api/v1/auth` | Identity | `Secure` is `false` in `appsettings.Development.json` only |
| `Auth:RateLimits:Login` / `Refresh` | 10 and 60 per minute per address | Identity | `PermitLimit` and `WindowSeconds` |
| `Bootstrap:AdminUsername` / `AdminDisplayName` / `AdminEmail` | `admin` / `Administrator` / none | `DbMigrator` | |
| `Maintenance:Enabled` | `true` | Identity | The hourly housekeeping. The tests turn it off |

Startup validation: Identity refuses to start without a valid signing key, naming the setting; a service that cannot reach Identity starts, reports *not ready* on its `security` check and refuses requests until the change feed is heard.

## HTTPS in development

The ASP.NET Core developer certificate secures the gateway and the services. macOS asks for your password once:

```bash
dotnet dev-certs https --trust
```

The Angular dev server serves HTTP and proxies `/api` to the gateway, so the browser never talks to a service directly.

## Production notes

- Give each HTTPS endpoint a real certificate (`Kestrel:Endpoints:Public:Certificate`).
- Set `AllowedHosts` on the gateway to the real host name; add the proxy's address to `ForwardedHeaders:KnownProxies` if one sits in front of it.
- Keep every `Internal:*` and database secret out of files: environment variables or the operating system's secret store.
- The services' public ports should accept connections from the gateway only (firewall or bind address).
- Which operating system, process supervisor and TLS termination point the client will use is an open question (plan, section 13).

## Email and password reset (Identity)

Email is normally set up on the screen **Administration → Settings → Mail Configuration**, which takes precedence over the `Email:*` keys below. `DataProtection:KeysPath` names the folder for the keys that encrypt its saved password (default: the service account's profile); back it up.

| Key | Default | Meaning |
|---|---|---|
| `Email:Host` | none | The SMTP server. With none, development writes emails to `Email:PickupDirectory` and Production sends nothing |
| `Email:Port` / `EnableSsl` | `587` / `true` | STARTTLS. (Implicit TLS on port 465 is not supported) |
| `Email:Username` / `Password` | none | Secrets: user-secrets or environment variables |
| `Email:FromAddress` / `FromName` | the user name / `Company ERP` | Who the email is from |
| `Email:OwnServer:AllowLocal` | `false` | A person may name a mail server of their own on this machine or in a private network, on any port and without a secure connection ([`adr/0054`](adr/0054-a-person-may-send-through-a-mail-server-of-their-own-and-finds-their-mail-in-operations-too.md)). For a developer's machine that tests with a mail server of its own. **Ignored on a production server**; leave it unset elsewhere |
| `Email:OwnServer:Ports` | `25`, `587`, `2525` | The ports a person may name for a mail server of their own |
| `Email:PickupDirectory` | `.run/mail` in Development | Where emails are written when there is no server. Ignored in Production. An email with attachments, such as an RFQ enquiry sent to a supplier from the RFQ window ([`adr/0049`](adr/0049-an-rfq-is-sent-to-its-suppliers-as-one-enquiry-each-by-id-only.md)), is a `.txt` file with its attachments in a folder of the same name ending in `-files`. It is from `Email:FromAddress`, or from a made-up address when that is empty |
| `Auth:ApplicationUrl` | `https://localhost:7100` (Development `http://localhost:4200`) | What links in emails start with |
| `Auth:PasswordResetLifetime` / `PasswordResetCooldown` | 30 min / 2 min | How long a link works; the least time between two emails to one person |
| `Auth:RateLimits:PasswordReset:PermitLimit` / `WindowSeconds` | `10` / `60` | Per client address |

## The mailbox suppliers answer to (Administration and Identity)

Enquiries and revisions go out from the sender address of **Administration → Settings → Mail Configuration**, and what suppliers answer there is read and put on their quotations ([`adr/0066`](adr/0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md)). It can be read only when that screen is set to **Microsoft 365**; through a mail server (SMTP) everything is sent, and quotations are added by hand. How the reading stands, and what is wrong when it cannot be done, is on **Operations → Settings → RFQ Settings**.

| Key | Default | Meaning |
|---|---|---|
| `SupplierReplies:Enabled` | `true` | Whether this installation reads the mailbox. What customers answer to proposals is read with it too ([`adr/0071`](adr/0071-a-proposal-offers-the-approved-prices-to-the-customer-and-goes-through-revisions-until-it-is-finalised.md)). **Set it to `false` on every installation but one**: a copy of a production database holds the same mail settings, would read the same mailbox, and may have an RFQ of the same number. The settings page then says that another installation reads it |
| `SupplierReplies:PollSeconds` | `120` | How often it is read (10 seconds to a day). "Check now" on the settings page reads at once |

What to set up in Microsoft 365, once, by an administrator of the tenant:

1. In the app registration that Mail Configuration names: the **application** permissions `Mail.Send` and `Mail.Read` of Microsoft Graph, with admin consent. Given in Entra they reach every mailbox of the tenant. To limit them to this one mailbox, assign the roles *Application Mail.Send* and *Application Mail.Read* with a scope in Exchange Online instead ([RBAC for Applications](https://learn.microsoft.com/en-us/exchange/permissions-exo/application-rbac)) and take the two away in Entra: a grant there would override the limit.
2. A client secret, typed into Mail Configuration by the person who made it. It expires: when it has, nothing is sent or read, and the settings page says so.
3. The display name of the mailbox: it is what suppliers see as the sender.
4. If people also write to suppliers by hand from this mailbox and it is a *shared* mailbox they send from with "Send As", the copies go to their own Sent Items and are not seen here, unless Exchange Online keeps them in the shared mailbox too: `Set-Mailbox <address> -MessageCopyForSentAsEnabled $true`.

An answer that went to a person instead of the mailbox is handed in by forwarding it **to the mailbox alone**, with the reference (`[Ref 10482]`) left in the subject or our sheet attached. What colleagues write to each other about an RFQ is not kept.

## The AI reader of RFQ files, and printing (Administration)

The AI reader (ADR 0051) exists only where a key is set. Set it as a secret, never in a file that is committed: `cd CompanyERP/Services/AdministrationService/Administration.API && dotnet user-secrets set RfqAi:ApiKey '...'` (or the environment variable `RfqAi__ApiKey`). With no key an unknown layout makes an RFQ with the files and no lines, and nothing is sent anywhere.

| Key | Default | Meaning |
|---|---|---|
| `RfqAi:ApiKey` | none | The key of the AI service. A secret. The customer's file leaves the server for the reading when it is set (and only for a layout no built-in reader knows) |
| `RfqAi:Model` | `claude-opus-5-5` | The model that reads |
| `RfqAi:PollSeconds` | `3` | How often the worker looks for a reading waiting to be done |
| `RfqAi:LeaseMinutes` | `10` | How long a worker holds a reading before another may take it up (a reading is tried three times at most) |
| `RfqAi:MaxTextCharacters` | `350000` | The most text of a workbook that is sent; a file with more is refused, never cut |
| `RfqAi:MaxOutputTokens` | `32000` | The most the reader may answer with |
| `Exports:MaxRows` | `10000` | How many rows a list may have to be printed or exported (ADR 0050); a list with more is refused, never cut. It was 5000 until the Manufacturer list passed that with an approved vendor list (5,700 manufacturers export as Excel in under a second and print as a PDF in two); the manufacturers are now suppliers, so the Supplier list (about 8,000 rows with them) is what comes closest |

To send real email from your machine:

```bash
cd CompanyERP/Services/IdentityService/Identity.API
dotnet user-secrets set Email:Host smtp.example.com
dotnet user-secrets set Email:Username you@example.com
dotnet user-secrets set Email:Password 'the app password'
dotnet user-secrets set Email:FromAddress you@example.com
```

Restart Identity afterwards.
