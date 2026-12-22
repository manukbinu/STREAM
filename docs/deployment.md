# Deployment notes

How to run the platform on a server. It describes what the platform needs and what to set; which operating system, process supervisor and TLS termination the client uses is still open (plan, section 13), so each point
is given in a form that works on any of them, with a systemd example where a command is needed. [`configuration.md`](configuration.md) lists every key; [`security-checklist.md`](security-checklist.md) is what to check
before the first real user; [`runbook-local.md`](runbook-local.md) is the same platform on a developer's machine.

## What runs

| Process | Listens (default) | Reached by | Notes |
|---|---|---|---|
| Gateway | 7100 HTTPS | browsers | The one public entry. Serves the built Angular application (`Spa:Root`) and routes `/api/v1/**` to the services |
| Identity | 7101 (public), 7201 (internal) | the gateway; the other services on 7201 | Users, sessions, roles, permissions, the signing key |
| Administration | 7102, 7202 | the gateway; Identity on 7202 (republish) | Companies, branches, financial years, settings, uploaded images (`Media:StoragePath`), the Operations records and their private files (`Files:StoragePath`) |
| Audit | 7103, 7203 | the gateway; the other services on 7203 | The activity log, in its own database |
| PostgreSQL | 5432 | the four processes, the migrator | `mainDB` (schemas `identity`, `administration`) and `activitylog` (schema `activity`) |

The internal ports (`72xx`) carry `/health/**` and `/internal/**` and must be reachable only from the machine or the private network the platform runs on. Nothing routes `/internal/**` from the gateway.
Browsers talk to the gateway and to nothing else: the application and the API are one origin, which is what the session cookie (`SameSite=Strict`, checked against `Auth:AllowedOrigins`) needs.

## Before the first start

1. **Runtime.** The ASP.NET Core 10 runtime on the servers; the .NET 10 SDK and Node only where the build is made. PostgreSQL 17 (the migration installs the trusted extension `btree_gist`; the owner role may do so). Clocks kept in step (NTP): tokens are checked with 30 seconds of skew.
2. **Build.** On a build machine: `dotnet publish -c Release` for `Gateway/CompanyERP.Gateway`, the three `*.API` projects and `Tools/CompanyERP.DbMigrator`, and `npm ci && npm run build` in `company-erp-ui` (the application is the `dist/company-erp-ui/browser` folder: copy it to the gateway's machine).
3. **Database.** As a PostgreSQL superuser, run `scripts/db/bootstrap.sql` once with `psql -v main_db=mainDB -v activity_db=activitylog` and a real password for each of the five roles (`-v main_owner_pw=... -v identity_app_pw=... -v administration_app_pw=... -v activity_owner_pw=... -v activity_app_pw=...`; `scripts/db/setup-local.sh` shows the call): it creates the roles, the two databases, their schemas and grants, and never drops anything. Make the server enforce `scram-sha-256` in `pg_hba.conf`:
   the local setup trusts localhost, which is not acceptable here. The application roles can only read and write their own schema; only the owner roles can change structure, and the services never receive an owner credential.
4. **Secrets**, as environment variables (the names use `__` for nesting), kept in a file only root and the service account can read, or in the platform's secret store. Nothing here goes in a repository.

   | Process | Variables |
   |---|---|
   | Identity | `ConnectionStrings__Identity`; `Jwt__SigningKeys__0__PrivateKeyPem` (an ECDSA P-256 key: `openssl ecparam -name prime256v1 -genkey -noout`); `Internal__ApiKeys__0`; `Outbox__Destinations__audit__ApiKey` (Audit's internal key) |
   | Administration | `ConnectionStrings__Administration`; `Identity__InternalApiKey` (Identity's internal key); `Outbox__Destinations__audit__ApiKey`; `Outbox__Destinations__identity__ApiKey` (Identity's internal key again); `Internal__ApiKeys__0` |
   | Audit | `ConnectionStrings__Audit`; `Identity__InternalApiKey`; `Internal__ApiKeys__0` |
   | Gateway | none (it holds no secret) |
   | DbMigrator | `ConnectionStrings__MainOwner`, `ConnectionStrings__ActivityOwner`; `Bootstrap__AdminPassword` for the first run only |

   Each internal key is at least 32 random characters (`openssl rand -hex 24`); a service accepts two at once, so a key can be changed without a gap.
5. **Settings** that differ from development (everything else keeps its default): `ASPNETCORE_ENVIRONMENT=Production` everywhere (no Swagger, no diagnostic endpoints, JSON logs, HSTS); on every process `AllowedHosts` (the real host name on the gateway) and `ForwardedHeaders__KnownProxies__0` if a proxy is in front; on Identity
   `Auth__AllowedOrigins__0=https://erp.example.com` (the public origin, exactly as the browser shows it; the sign-in cookie is refused from any other); on the gateway `Spa__Root=/srv/erp/ui` (the folder of the build; a Production gateway refuses to start if it is not one) and, when the services are not on its own machine, the
   cluster addresses (`ReverseProxy__Clusters__identity__Destinations__primary__Address=http://10.0.0.11:7101/` and the same for `administration` and `audit`) and the health addresses (`Downstream__Services__identity__HealthUrl`, ...). On Administration `Media__StoragePath=/var/lib/erp/media` and `Files__StoragePath=/var/lib/erp/files` (two folders only the service can write, outside any web root, backed up with the database).
6. **TLS.** Either the gateway terminates it itself (`Kestrel__Endpoints__Public__Url=https://0.0.0.0:443` with `Kestrel__Endpoints__Public__Certificate__Path` and `__Password`, or `__Subject` and `__Store`), or a reverse proxy does (nginx, Caddy, IIS, a cloud load balancer): then the gateway listens on a private address, the proxy sends `X-Forwarded-For` and
   `X-Forwarded-Proto` and its address is in `ForwardedHeaders__KnownProxies`, and the proxy must keep the `Origin`, `Cookie` and `X-Erp-Client` headers and send the application's pages and the API to the gateway unchanged. The services' public endpoints may be plain HTTP on a private or loopback address when the network between them and the gateway is private
   (`Kestrel__Endpoints__Public__Url=http://127.0.0.1:7101`, and the matching cluster address); use HTTPS with certificates when they are on other machines. Firewall the services' public and internal ports to the gateway and the machines of the platform.

## Email

After the first start, set up email in **Administration → Settings → Mail Configuration**. Set `DataProtection__KeysPath` to a folder only Identity can read, and back it up. `Auth__ApplicationUrl` is still needed.

What suppliers answer is read from the mailbox of that page, with Microsoft 365 only, and **by one installation**: on every other one (a test server, a developer's copy of the database) set `SupplierReplies__Enabled=false` on Administration ([`configuration.md`](configuration.md#the-mailbox-suppliers-answer-to-administration-and-identity)).

Alternatively, configure the server instead:

Identity sends the "reset your password" email. Set `Email__Host`, `Email__Port` (587), `Email__Username`, `Email__Password` (a secret), `Email__FromAddress`, and `Auth__ApplicationUrl=https://erp.example.com` (what the link in the email starts with). Without `Email__Host` no email is sent and Identity logs an error each time one is asked for.

## First start

```bash
# 1. the structure, the first administrator, and the organization's look (owner credentials; safe to repeat)
dotnet CompanyERP.DbMigrator.dll
# 2. the processes, in this order (a service that starts before Identity reports "not ready" until it hears from it, so the order is a courtesy)
systemctl start erp-identity erp-audit erp-administration erp-gateway
# 3. the platform is up when this answers Healthy
curl -s https://erp.example.com/health/ready
```

**The look a new server starts with** (the organization's colours, font and layout, and its themes) is the one saved in `Services/AdministrationService/Administration.Infrastructure/Persistence/Seed/organization-look.json`, built into the migrator ([0037](adr/0037-a-new-installation-starts-with-the-saved-look.md)). Everybody who signs in starts with it, and an administrator may change it on the Organization Defaults screen; the seed never overwrites what an administrator chose. To change what new servers get, change the look on a running system, run `scripts/db/export-look.sh`, commit the file and build again.

A systemd unit looks the same for all four (change the name and the assembly):

```ini
[Unit]
Description=Company ERP identity service
After=network-online.target postgresql.service

[Service]
WorkingDirectory=/srv/erp/identity
ExecStart=/usr/bin/dotnet /srv/erp/identity/CompanyERP.Identity.API.dll
EnvironmentFile=/etc/erp/identity.env
Environment=ASPNETCORE_ENVIRONMENT=Production
User=erp
Restart=on-failure
RestartSec=5
NoNewPrivileges=true
ProtectSystem=strict
ReadWritePaths=/var/log/erp /var/lib/erp

[Install]
WantedBy=multi-user.target
```

The first administrator is `admin` with the password given in `Bootstrap__AdminPassword`; the account must change it at the first sign-in. Remove the variable afterwards. From then on people are added in the application (Administration, Users).

## Upgrading

1. Stop nothing yet. Run the migrator (`dotnet CompanyERP.DbMigrator.dll`): migrations are additive and the running version keeps working against them.
2. Replace the binaries and restart the processes one at a time, Identity last. Several instances of a service can run side by side behind the gateway (each polls the change feed with its own cursor; each outbox dispatcher leases the events it delivers), so a rolling restart loses no request that retries.
3. Replace the application folder (`Spa:Root`) at the same time as the gateway; the page is never cached, the scripts and styles are named by their content, so no browser keeps a stale build.

## Looking after it

- **Health.** `/health/live` (is it running) and `/health/ready` (is it able to work: database, Identity's change feed, the Audit service) on the internal port of each service and on the gateway; the gateway's `/health/ready` reports all of them. Point the monitor at the gateway.
- **Delivery.** Every service with an outbox reports its backlog; Administration → Activity → Activity Log shows a banner when a service is behind, and `GET /api/v1/administration/activity-logs/sources` says which. Events that were rejected repeatedly are parked, not lost: `scripts/ops/requeue-outbox.sh` puts them back.
- **Logs.** JSON to the console of each process (the supervisor keeps them) and, with `FileLogging__Enabled=true`, a rolling file per service. They carry a correlation id that is also in every API error and every activity entry. Secrets are never logged.
- **Backups.** `pg_dump` of `mainDB` and of `activitylog` (the activity log is append-only and cannot be repaired from `mainDB`), and the media and files folders, together, at the same moment if the images and documents matter. A restore is the reverse and the migrator; practise it once before it is needed.
- **Keys.** To change the signing key add a new one as `Jwt__SigningKeys__0__PrivateKeyPem` and move the old one to `__1__`; Identity signs with the first and publishes both, so tokens signed with the old one stay valid until they expire (10 minutes). Remove the old one after an hour. To change an internal key, put the new one first in `Internal__ApiKeys__0` and the old one in `__1__` on the receiving
  service, change the senders, then drop the old one. The database passwords are changed in PostgreSQL and in the connection strings, one service at a time.
- **Limits.** `RateLimiting__Global__*` on the gateway (per client address: behind a proxy the address is the real client's only if the proxy is in `ForwardedHeaders__KnownProxies`), `Auth__RateLimits__Login__*` and `Refresh` on Identity (ten sign-ins a minute per address by default), the upload limit of 5 MiB on the media route, the outbox and the change-feed intervals in [`configuration.md`](configuration.md).
- **Time.** Everything is stored in UTC; a company's time zone decides which financial period is "today".

## Not decided yet

Which server operating system, which process supervisor and where TLS ends are the client's to say; the sections above work for any of them. Sizing is not done: one machine runs the whole platform comfortably for an organization of this kind, and each service can be given its own machine
or several instances without a change to the code. A retention period for the activity log is an open question in the plan.
