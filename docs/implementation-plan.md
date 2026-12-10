# Company Operations ERP — implementation plan

Foundation → Authentication → Administration module, built in reviewable stages: 1 to 9, plus 3B and 5B inserted on 2026-12-09 for the working context and financial periods.

## Context

You want an enterprise ERP on Angular 22, .NET 10 and PostgreSQL, built as microservices with Clean Architecture and delivered stage by stage so the client can review each one. The workspace (`/Users/mac/Manu/STREAM`) is empty, so this is a greenfield build. The first deliverable is a polished Authentication system and a fully functional Administration module (Company, Branch, User, Role), with flexible RBAC, a centralized Activity Log in its own database, and deep UI personalization.

Your added rule shapes the whole frontend: **every commonly used UI item — Save, Cancel and every other reusable control — is a shared component.** Feature screens never hand-roll their own.

Nothing is built until you approve this plan. After approval I build one stage, verify it, show you the result and wait for your go-ahead. The design below was also put through an independent architecture review; its findings are folded in.

**Amendment of 2026-12-09: financial periods and the working context.** The client's requirements for financial years, financial periods and a working context of company, branch, financial year and financial period were approved as [`implementation-plan-financial-context.md`](implementation-plan-financial-context.md) and are folded into the sections below. That document keeps the full design, the business rules (R1 to R16) and the files each stage touches; [ADR 0016](adr/0016-working-context.md) and [ADR 0017](adr/0017-financial-years-and-periods.md) record the decisions.

## Decisions you have already made

| Topic | Decision |
|---|---|
| Shared components | Our own design system: custom-styled `erp-*` components on Angular's first-party headless primitives (CDK + Angular Aria). No third-party visual library. |
| Permission levels | **Cascade down.** A grant or deny at Module / Section / Menu / Page level covers everything beneath it, including pages added later. |
| Database names | Exactly `mainDB` and `activitylog`, on the same PostgreSQL server. |
| Naming | Code keeps the spec's default (`CompanyERP` solution, `company-erp-ui` app). The interface shows a default name until a company is created, then shows that company's name (§12, item 1). |
| Settings module | A new top-level **Settings** module holds all the personalization menus: Typography, Theme, Navbar, Sidebar, Layout, Login Page and Organization Defaults (§7.2). |
| Logout | **Logout** is always the last item of the main menu (§7.5). |
| Pacing | Pause after each stage, including the inserted 3B and 5B. |
| Git | One branch (`main`) for everything. No new branch per push or per stage. |
| Visual identity | **Glass layers with neumorphic controls**, the only look, in light and dark. Personalization tunes colours, radius, density and an effects level (full / reduced / off); it never offers another style (§7.2, [ADR 0014](adr/0014-neumorphic-glass-visual-identity.md)). |
| Record forms | **Every Create opens the shared popup form; Edit and View reuse it.** No create or edit pages. The popup sizes itself to the form. View and Edit can be reached by link; Create cannot (§7.3, [ADR 0015](adr/0015-modal-first-record-forms.md)). |
| Quality bar | The entire interface must be good and modern: one design language for every surface, checked with screenshots at every stage gate (§7.2). |
| Working context | Company, branch, financial year and financial period, chosen in the header, kept per browser tab and remembered per user; sent in request headers and validated by the backend on every request (§5, [ADR 0016](adr/0016-working-context.md)). |
| Branch and period on tables | Branch- and period-dependent tables derive from `BranchEntity`, `FinancialPeriodEntity` or `BranchFinancialPeriodEntity`: `company_id` plus `branch_id` and/or `financial_period_id`, with composite foreign keys. Global master data and configuration tables carry neither (§2.2, [ADR 0016](adr/0016-working-context.md)). |
| Financial calendar | Financial years and periods belong to one company each, with Draft, Open, Closed and Locked and authorized reopening, under Administration → Basic → Financial Management ([ADR 0017](adr/0017-financial-years-and-periods.md)). |

## Verified on this machine (2026-12-09)

| Item | Finding | Consequence |
|---|---|---|
| .NET SDK | 10.0.404 | .NET 11 is already out, so "latest" on NuGet is 11.x. Every package and tool is pinned to its 10.x line; `global.json` pins the SDK. |
| Angular | CLI 22.3.0, Angular 22.3.2 | New apps are standalone, zoneless and OnPush by default; Vitest is the test runner; 2025 file naming (`button.ts`, no `.component`); TypeScript 6. |
| Angular CDK / Aria | 22.3.2; Aria is stable in v22 | Aria provides headless accordion, combobox, grid, listbox, menu, tabs, toolbar and tree. CDK provides overlay, dialog, a11y, table, scrolling. Date picker, tooltip and data table are ours to build on those. |
| PostgreSQL | 17.12 (Homebrew), initialised but **not running**; localhost auth is `trust` | Stage 2 starts it and creates roles and databases. Role privileges still apply under `trust`; production must use `scram-sha-256`. |
| Node / npm | 26.14 / 11.21 | Fine for Angular 22. |
| Tooling gaps | `dotnet-ef` not installed; no git repo; HTTPS dev certificate exists but is not trusted | `dotnet-ef` 10.0.16 as a pinned local tool; `git init -b main`; you trust the certificate once (§16). |
| Ports | macOS AirPlay claims 5000 and 7000 when enabled | Gateway 7100; Identity 7101; Administration 7102; Audit 7103; internal-only ports 7201–7203; Angular 4200. |

---

## 1. Architecture

### 1.1 Services and boundaries

```
Browser — Angular 22 (dev https://localhost:4200, production: same origin as the gateway)
   │  /api/v1/**   access token in the Authorization header, refresh token in an HttpOnly cookie
   ▼
Gateway (YARP) :7100 — the only public entry
   ├─ /api/v1/auth/**, /api/v1/me/**, /api/v1/administration/{users,roles,permissions}/**  → Identity        :7101 ─┐ database "mainDB"
   ├─ /api/v1/administration/{companies,branches}/**, /api/v1/settings/**, /api/v1/public/** → Administration  :7102 ─┘ (one schema per service)
   │     also /api/v1/administration/{financial-years,financial-periods}/** and /api/v1/me/working-context (more specific than /me/**)
   └─ /api/v1/administration/activity-logs/**                                              → Audit           :7103 ── database "activitylog"

Service → service: internal endpoints on separate loopback-only ports (7201–7203), authenticated with internal API keys
```

| Service | Owns | Why it is separate |
|---|---|---|
| **Gateway** | Routing, TLS, security headers, coarse rate limiting, correlation id, serving the built Angular app in production | One public origin; services stay on the internal network. |
| **Identity** | Users and credentials, sessions and refresh tokens, roles, the permission catalog, role and user permission assignments, user ↔ company/branch access, the permission evaluator, signing keys | Security-critical and cohesive: a user, their roles and their permissions change in one transaction, and login depends on no other service. |
| **Administration** | Companies, branches, financial years and periods, each user's remembered working context, company settings, system settings, appearance (themes, organization defaults and locks, user preferences, login branding, uploaded logos and backgrounds) | Organization master data that later business modules will also consume, and settings that will keep evolving with client feedback. |
| **Audit** | Activity log ingestion and querying, in its own database | Required by the spec; must not sit in the path of business transactions. |

Four deployables is the minimum the spec names; nothing further is added.

**Public URLs are organised by module, not by service.** The Angular app calls `/api/v1/administration/users` and `/api/v1/administration/companies` without knowing that Identity answers the first and Administration the second, and an endpoint can move between services later without a client change. This is the one clarification to the spec's layout: the *Administration module* is one menu, but Users and Roles are served by Identity. Splitting users from their credentials would turn "create user" into a distributed transaction.

### 1.2 Clean Architecture inside each service

| Layer | Contains | May reference |
|---|---|---|
| `*.Domain` | Entities, value objects, domain events, business rules, domain exceptions | SharedKernel only |
| `*.Application` | Commands, queries, handlers, DTOs, validators, the service's DbContext interface, authorization requirements | Domain, Common.Application |
| `*.Infrastructure` | EF Core DbContext, entity configurations, migrations, outbox, HTTP clients, file storage | Application, Common.Infrastructure |
| `*.API` | Controllers, DI wiring, middleware, authentication, OpenAPI | Application, Infrastructure, Common.Web, Observability |

- One handler per command or query, injected directly into the controller action. Validation, the transaction and logging are applied as decorators. There is no mediator library and no home-made dispatcher; MediatR, AutoMapper and MassTransit are also avoided because they are now commercially licensed.
- Handlers use a per-service DbContext interface (EF Core abstractions only) rather than a repository per entity; repositories appear only where an aggregate load is non-trivial. Recorded as an ADR.
- Architecture tests fail the build if a layer or a service references something it must not, and if Identity ever calls another service on a request path.

### 1.3 Solution structure

```
/Users/mac/Manu/STREAM/
├─ CompanyERP/
│  ├─ CompanyERP.slnx · global.json · Directory.Build.props · Directory.Packages.props · .editorconfig
│  ├─ BuildingBlocks/
│  │  ├─ SharedKernel/      Entity, AuditableEntity, the company, branch and period base entities, ISoftDeletable, SystemIdentity, Result/Error, paging, ICurrentUser, OrgContext
│  │  ├─ Common/
│  │  │  ├─ Common.Application/     handler contracts, validation / transaction / logging decorators
│  │  │  ├─ Common.Infrastructure/  BaseDbContext, audit + soft-delete interceptors, conventions, named filters, write guard, posting guard, outbox, activity capture
│  │  │  └─ Common.Web/             error contract, exception handler, JWT setup, [HasPermission], the working-context middleware with [RequireOrgContext], [RequireBranch] and [RequireFinancialPeriod], snapshot cache, versioning, OpenAPI, rate limits
│  │  ├─ Observability/     Serilog setup, enrichers, request logging, health checks, metrics
│  │  └─ Contracts/         integration events, internal DTOs, permission manifests + code constants, header and activity-type names (records and constants only)
│  ├─ Services/
│  │  ├─ IdentityService/        Identity.Domain · .Application · .Infrastructure · .API
│  │  ├─ AdministrationService/  Administration.Domain · .Application · .Infrastructure · .API
│  │  └─ AuditService/           Audit.Domain · .Application · .Infrastructure · .API
│  ├─ Gateway/CompanyERP.Gateway/
│  ├─ Tools/CompanyERP.DbMigrator/     applies migrations + idempotent seeds with the owner credential
│  └─ Tests/
│     ├─ UnitTests/         BuildingBlocks · Identity · Administration · Audit · Architecture
│     └─ IntegrationTests/  shared fixtures · Identity · Administration · Audit
├─ company-erp-ui/          Angular 22 workspace (§7)
├─ docs/                    architecture.md · database.md · configuration.md · runbook-local.md · adr/
├─ scripts/                 db/create-databases.sh · db/migrate.sh · dev/run-all.sh · test-all.sh
└─ README.md · CLAUDE.md · .gitignore
```

`Common` is three small projects rather than one so that Application layers never pick up EF Core providers or ASP.NET by reference.

### 1.4 How services talk to each other (no broker, no Docker)

| Need | Mechanism |
|---|---|
| Validate a JWT | Identity publishes a minimal discovery document and JWKS; every service and the gateway use standard `AddJwtBearer(Authority = Identity)`. Only Identity holds the private key. |
| Check a permission in another service | The service fetches the user's **security snapshot** from Identity and caches it; a pull-based change feed keeps the cache fresh (§4.3). |
| Know which companies and branches exist and are active | Identity keeps a small local replica of companies and branches, fed by Administration's outbox, with a reconciliation endpoint to rebuild it. Login and scope checks therefore never call another service. |
| Reference a branch or a financial period from another service's table | That service keeps a replica of branches and periods with the same ids, fed by Administration's outbox and rebuildable, and its foreign keys point at the replica. No key crosses a schema ([ADR 0016](adr/0016-working-context.md)). |
| Deliver activity events and company/branch changes | **Transactional outbox** in each service's schema and a background dispatcher that delivers over HTTP, at least once (§6). The transport sits behind an interface so RabbitMQ can replace it later. |
| Protect internal endpoints | A separate loopback-only port per service plus internal API keys (two valid at once, so they can be rotated). The gateway has no route to them. |

---

## 2. Database design

### 2.1 Databases, schemas and roles

| Database | Schema | Used by | App role (least privilege) | Owner role (migrations only) |
|---|---|---|---|---|
| `mainDB` | `identity` | Identity service | `erp_identity_app` — DML on `identity` only | `erp_main_owner` |
| `mainDB` | `administration` | Administration service | `erp_administration_app` — DML on `administration` only | `erp_main_owner` |
| `activitylog` | `activity` | Audit service | `erp_activity_app` — **INSERT and SELECT only** | `erp_activity_owner` |

- `mainDB` has a capital letter, so it is created quoted (`CREATE DATABASE "mainDB"`) and is case-sensitive everywhere. Test databases are `mainDB_test` and `activitylog_test`, so tests never touch development data.
- Three DbContexts, three migration sets, three migration-history tables, separate connection strings. Moving `activitylog` to another server later is a connection-string change.
- No foreign key and no grant crosses a service boundary, so each schema can be lifted into its own database later.
- Applications never migrate themselves outside Development; `DbMigrator` runs with the owner credential.

### 2.2 Standard audit columns

Every table gets the eight columns from one base entity (`AuditableEntity`) and one shared EF convention, so a new table cannot omit them.

| Spec name | Physical column | Type | Rule |
|---|---|---|---|
| Id | `id` | `BIGINT` identity, primary key | |
| CreatedBy | `created_by` | `BIGINT NOT NULL` | Acting user, or the system identity |
| CreatedAt | `created_at` | `TIMESTAMPTZ NOT NULL` | Set on insert, UTC |
| ModifiedBy / ModifiedAt | `modified_by`, `modified_at` | `BIGINT` / `TIMESTAMPTZ` | Set on every update |
| DeletedBy / DeletedAt | `deleted_by`, `deleted_at` | `BIGINT` / `TIMESTAMPTZ` | Set on soft delete |
| IsDeleted | `is_deleted` | `BOOLEAN NOT NULL DEFAULT false` | |

- Physical names are snake_case, the PostgreSQL convention (PascalCase would need quoting in every query). The C# properties keep the spec's names.
- A `SaveChanges` interceptor fills the columns and turns a delete into a soft delete. A named global query filter (`SoftDelete`, EF Core 10) hides deleted rows; restore lifts that one filter only. The parameterless `IgnoreQueryFilters()` is banned by an analyzer so nobody lifts company isolation by accident.
- **System identity:** user id `1` (`system`, cannot log in) is a real row, so system-created records are never ambiguous. Ids below 1000 are reserved for seeded rows.
- `created_by` / `modified_by` / `deleted_by` are real foreign keys to `users` inside the `identity` schema; in other schemas they are logical references.
- Join tables are full entities with their own `id` and audit columns. Unique indexes are partial (`WHERE is_deleted = false`). Optimistic concurrency uses PostgreSQL's `xmin`, so no ninth column is needed.
- A test queries `information_schema` and fails if any table in any schema lacks one of the eight columns or has the wrong type. Exemptions are an explicit allow-list (§12, item 10).

**Branch and financial period columns** (amendment of 2026-12-09, [ADR 0016](adr/0016-working-context.md)). A table that belongs to a branch or a financial period derives from `BranchEntity`, `FinancialPeriodEntity` or `BranchFinancialPeriodEntity`; company-wide data derives from `CompanyEntity`. Such a table has `company_id` and, as it needs, `branch_id` and `financial_period_id`, each `BIGINT NOT NULL` and indexed, with composite foreign keys `(branch_id, company_id)` and `(financial_period_id, company_id)`, so a row's company, branch and period cannot disagree. The values are stamped from the validated context on insert, never bound from a request and never changed. Global master data and configuration tables carry neither column. A schema test reads the real database and enforces all of this, with an explicit allow-list for the exceptions.

### 2.3 Tables

**`mainDB.identity`**

| Table | Purpose and key columns |
|---|---|
| `users` | username, email (both unique, case-insensitive), password_hash, display_name, is_active, is_system, must_change_password, failed_login_count, lockout_end_at, last_login_at, has_all_companies_access, authz_stamp |
| `user_sessions` | One row per login: user_id, is_persistent (remember me), ip_address, user_agent, last_seen_at, expires_at, revoked_at, revoked_reason |
| `refresh_tokens` | session_id, token_hash (SHA-256, unique), parent_id, expires_at, used_at, revoked_at |
| `roles` | code, name, description, is_active, is_system, authz_stamp |
| `user_roles` | user_id, role_id, plus nullable company_id / branch_id (empty = applies everywhere; see §12, item 2) |
| `permission_nodes` | The catalog tree, which also drives navigation: parent_id, node_type (module / section / menu / page), code, name, icon, route, sort_order, is_active |
| `permission_actions` | code, name, sort_order — View, Create, Edit, Delete, Approve, Reject, Export, Print, Import, plus a built-in "All actions"; also Restore (§12, item 5) and, for financial years and periods, Open, Close, Lock, Reopen and Reopen locked (ADR 0017) |
| `permissions` | The valid page + action pairs and their flat code — what endpoints check and what the matrix offers |
| `role_permissions` | role_id + node (any level) + action (one, or All) — a grant |
| `user_permissions` | user_id + node (any level) + action + effect (`grant` or `deny`) + reason — stored separately from role grants, as the spec requires |
| `user_org_access` | user_id, company_id, branch_id (empty = every branch of that company, including future ones), is_default |
| `org_companies` · `org_branches` | Local replica of Administration's companies and branches (id, code, name, is_active, version), so assignments have real foreign keys |
| `outbox_messages` | event_id, destination, type, payload (jsonb), occurred_at, status, attempts, next_attempt_at, last_error, processed_at |

**`mainDB.administration`**

| Table | Purpose and key columns |
|---|---|
| `companies` | code, name, legal_name, registration_number, tax_number, email, phone, website, address fields, logo_asset_id, time_zone, is_active |
| `branches` | company_id (FK), code (unique per company), name, email, phone, address fields, is_active; alternate key (id, company_id) for composite references |
| `financial_years` | company_id (FK), code (unique per company), name, start_date and end_date (`date`), status (Draft, Open, Closed, Locked), is_active, status_changed_at, status_changed_by; no two live years of a company overlap (exclusion constraint); alternate key (id, company_id) |
| `financial_periods` | company_id, financial_year_id (composite FK with company_id to the year), sequence_number, code, name, start_date, end_date, status, is_active, status_changed_at, status_changed_by; no two live periods of a company overlap; alternate key (id, company_id) |
| `user_working_contexts` | user_id, company_id, the last branch_id and financial_period_id used there, last_used_at: the remembered working context, per user and company |
| `company_settings` · `system_settings` | key + value (jsonb) |
| `themes` · `appearance_policies` · `user_preferences` · `login_page_settings` | Personalization (§7.2): named themes, organization defaults and locked keys, per-user settings, login branding |
| `media_assets` | Uploaded logos and backgrounds: file_name, content_type, size_bytes, storage_path, checksum |
| `outbox_messages` | Same shape as above |

**`activitylog.activity`**

| Table | Columns |
|---|---|
| `activity_logs` | id (the ActivityLogId), event_id (unique, for idempotency), user_id, username, company_id, branch_id, financial_period_id (where it applies), activity_type, module_name, section_name, entity_name, record_id, action_description, old_values (jsonb), new_values (jsonb), activity_date_time, ip_address, browser_information, device_information, request_id, correlation_id, additional_metadata (jsonb), source_service, plus the eight audit columns |

- Indexes, each ending in time descending: time; user; company + branch; company + financial period; entity + record (record history); module + section; activity type. A plain index on correlation id. No index on the JSON values.
- The log is paged by keyset ("older / newer") rather than by page number, so deep history stays fast and no exact total is counted.
- **Monthly partitioning is deferred on purpose.** PostgreSQL would require the primary key to become (id, activity time), which breaks the spec's "Id is the primary key" rule. It becomes worthwhile once a retention period is set — a client decision (§13).

---

## 3. Authentication and JWT

| Concern | Design |
|---|---|
| Passwords | `PasswordHasher<T>` (PBKDF2-HMAC-SHA512, per-user salt, raised iteration count, automatic re-hash on login when parameters change). Full ASP.NET Core Identity stores are not used because their tables break the BIGINT-id and eight-column rule. |
| Access token | JWT signed with an asymmetric key (ES256, key id for rotation), about 10 minutes, containing only user id and session id — **no permissions and no company inside**, so a permission change never waits for a token to expire and two tabs can work in different companies. Held in memory in Angular, never in localStorage. |
| Refresh token | Opaque 256-bit random value, stored only as a hash. Sent as an `HttpOnly; Secure; SameSite=Strict` cookie scoped to the auth path. |
| Rotation | A new refresh token on every use. Re-use of an old token outside a short concurrency leeway revokes the whole session and writes a security activity event. Angular makes refresh single-flight across browser tabs, so two tabs or a retried request never look like theft. |
| Revocation | Logout, deactivation, password change or an admin action revokes the session; revoked session ids travel in the security snapshot, so the access token dies within seconds, not after 10 minutes. |
| Remember me | Unticked: session cookie with a server-side idle timeout. Ticked: persistent cookie with a sliding window and an absolute maximum. |
| Failure handling | One generic "invalid credentials" message (no account enumeration); lockout after repeated failures; rate limiting on login and refresh (per IP and per account); failed attempts are activity-logged without the password. |
| CSRF | Cookie endpoints require `SameSite=Strict`, an origin check and a custom header. |
| Password management foundation | Change own password, admin reset with forced change at next login, configurable policy. Email-based "forgot password" is deferred until an email provider is chosen. |

Endpoints: `/api/v1/auth/{login, refresh, logout, change-password}` and `/api/v1/me`, `/me/permissions`, `/me/navigation`.

---

## 4. RBAC and permission evaluation

### 4.1 Catalog

- The catalog is a tree — module → section → menu → page — plus a list of actions.
- **Two kinds of module.** A *business* module (Administration and every future one) always has the four standard sections: Basic, Activity, Report, Settings. A *system* module lists its menus directly, without sections. **Settings** is the first system module: it is where personalization lives, not a business area.
- Inside the Settings module, the personal pages (Typography, Theme, Navbar, Sidebar, Layout) are open to every signed-in user, within whatever the administrator has locked. The administrative pages (Login Page, Organization Defaults) are permission-controlled like any other page.
- A permission is granted or denied on a **node at any level** for **one action or all actions**. "The whole Administration module", "View across the Basic section" and "Create on the Companies page" are each a single row, which covers all five levels in the spec.
- Each module is described once by a manifest in `Contracts`. The migrator upserts manifests into the catalog by code and deactivates entries that disappear — it never deletes them. A future module registers its permissions by adding a manifest; the engine is not touched.
- Actions are rows, not an enum, so a new action is data. Endpoints check flat codes such as `administration.basic.companies.company.create`.

### 4.2 Evaluation — one pure function, in Identity

For a page and an action, take the page and all its ancestors, then apply the spec's order across that whole chain:

1. An explicit user **deny** on any node of the chain (for that action or for all actions) → **denied**.
2. Otherwise an explicit user **grant** on the chain → **allowed**.
3. Otherwise a grant from any **active role** on the chain → **allowed**.
4. Otherwise → **denied**.

"Higher-level security restrictions" are a separate gate that no grant can bypass:

- the session is valid and not revoked; the account is active and not locked; no forced password change is pending;
- the company and branch in use are assigned to the user and are themselves active, and the financial period in use belongs to that company and can be selected (§5);
- the module or page is enabled in the catalog;
- system safeguards: system rows are immutable, the last administrator cannot be removed or denied, nobody deactivates their own account, and nobody can grant a permission they do not hold or manage users outside their own scope.

There is no super-user bypass flag: the System Administrator role is simply granted at every module root.

The same function returns both the flat set of allowed codes (for enforcement) and the reason for each cell — which roles grant it and at which level, or which direct grant or deny decides it. The admin screens render those reasons as inherited / directly granted / explicitly denied, so what is displayed cannot drift from what is enforced. Table-driven unit tests cover every row of the spec's §8.5 examples, multiple roles and the cascade cases.

### 4.3 Making changes take effect without re-login

- Identity computes a per-user **security snapshot**: active flag, allowed permission codes, company/branch scope, revoked session ids, and a version.
- Every change that matters — a user's roles, a role's permissions, direct grants or denies, status, scope, sessions — stamps the affected user or role in the same transaction.
- Every service instance polls a small **change feed** on Identity about every two seconds and drops the snapshots of whatever changed. Each instance keeps its own cursor, so this stays correct with several instances of a service and needs no registry. A change is live everywhere within a few seconds.
- A time-to-live is the safety net. If Identity is unreachable for several minutes, services fail closed rather than trust stale permissions.
- Every API response carries the caller's snapshot version in a header; Angular re-fetches permissions and navigation when it sees a newer one, so menus and buttons update while the user keeps working.

### 4.4 Enforcement

Every endpoint declares its access rule — `[HasPermission("…")]`, authenticated-only, or explicitly public (login, refresh, public branding, health, JWKS). An undeclared endpoint is denied by default and also fails an architecture test. Angular hides menus, routes and buttons with a guard, a structural directive (`*erpHasPermission`) and permission-aware shared buttons, as convenience only. The backend is always the authority.

---

## 5. Multi-company, multi-branch and the working context

- A user's scope is the set of companies and branches they are assigned to. `has_all_companies_access` exists for the bootstrap administrator; nobody else gets everything by default.
- The **working context** is company, branch, financial year and financial period. The period identifies its year, so three ids travel, in **request headers only** (`X-Company-Id`, `X-Branch-Id`, `X-Financial-Period-Id`), validated on every request: company and branch against the snapshot, the period against the period data. Every header that is sent is checked. Endpoints that need a context declare `[RequireOrgContext]`, `[RequireBranch]` or `[RequireFinancialPeriod]`; a missing header is a 400, never a silent default.
- The context is chosen in the header and kept per browser tab, so two tabs can work in two companies. The server remembers the last branch and period per user and company (`user_working_contexts`), and the next sign-in restores them ([ADR 0016](adr/0016-working-context.md)).
- Reads: business entities get named query filters (`Company`, `Branch`) alongside `SoftDelete`, so isolation is applied by the data layer rather than remembered in each query. With no branch selected, only the branches assigned to the user are visible. The financial period does not filter reads: lists default to the selected period through a shared helper, and a record in another period stays reachable by its link.
- Writes: `SaveChanges` stamps company, branch and financial period from the context, rejects any attempt to change them, and they are never bound from request bodies. Raw SQL on scoped entities is banned.
- Posting: a transaction is refused when its period is not Open (Draft, Closed, Locked or inactive) or does not contain the transaction's date. The check runs twice: in a decorator before the handler (`IPostsToPeriod`), and in `SaveChanges`, which reads the period with a share lock so that a close waits for writes in flight (the posting guard, [ADR 0016](adr/0016-working-context.md)).
- Background jobs: the context is three-state — unset, scoped, or system with a stated reason. Reading it while unset throws, so a job without a context fails loudly instead of returning nothing or everything.
- Deactivating a company or branch masks it from every user's scope without deleting assignments, so reactivating restores access. The creator of a company or branch is given access to it automatically.
- Functional permissions (what you may do) and organizational scope (where you may do it) are evaluated independently, and both must pass.
- One generic integration test calls every scoped endpoint with another company's ids, and with a branch the user is not assigned to, and expects refusal.

---

## 6. Activity logging

```
Business change ──┐ one database transaction
                  ├─► entity rows (audit columns filled)
                  └─► outbox_messages row (the activity event)
                         │  background dispatcher: batches, backoff, pauses while the receiver is down
                         ▼
        Audit service  POST /internal/v1/activity-events   (idempotent on event_id)
                         ▼
        activitylog.activity.activity_logs   (INSERT/SELECT only; a trigger refuses UPDATE and DELETE)
```

- **Capture:** an EF interceptor records create, update, delete and restore for audited entities. Changes are collected before the save, database-generated ids are read after it, and the outbox row is written in the same transaction, so no event carries a temporary id.
- **Value shape:** flat JSON keyed by property name — changed properties only on update, full values on create and delete; enums as names, timestamps in ISO UTC. Display labels (the record's name, and names for foreign-key values) go into the metadata, so a diff reads "Viewer → Accountant" rather than "3 → 5".
- **Explicit events** for what is not a simple row change: login, logout, failed login, permission granted or revoked, role assigned or removed, account status changed, settings changed; a financial year or period opened, closed, locked or reopened (raised by the entity itself, with the reason); the active company, branch or financial period changed (one entry per action, with the old and new context). These are recorded against the root record (for example *User 7*), so "history of this user" includes their role and permission changes. Events about failures are written in their own transaction, since the business transaction rolled back or never existed.
- **Financial period:** every entry carries `financial_period_id` where it applies: the record belongs to a period, the event concerns a year or a period, or it is a context change. A change to a company or a user carries none.
- **Never stored:** properties marked sensitive (password hashes, token hashes, secrets) are excluded at the source, and the Audit service scrubs a deny-list of keys again on arrival.
- **No lost events, no synchronous dependency:** the event commits with the business change or not at all. If the Audit service is down, business continues and the outbox drains when it returns. An outage pauses delivery without using up an event's attempts; only an event the receiver rejects counts, and after N rejections it is parked, alerted on and re-queueable — never dropped.
- **Monitoring:** pending count, oldest undelivered age and parked count feed health checks, metrics and warning logs; the Activity Log screen shows when a source service is behind.
- **Immutability:** no update or delete endpoint exists, the database role cannot UPDATE or DELETE, and a trigger refuses both.
- **Admin screens:** search and filter by user, company, branch, financial period, module, section, activity type and date range; detail view; old-versus-new comparison; history of a single record; a user's own activity tab on the user screen. Access needs the Activity Log permission, and results are limited to the viewer's company/branch scope.

---

## 7. Angular application

### 7.1 Workspace

`company-erp-ui` — standalone components, zoneless, OnPush, signals for state (no NgRx), **Reactive Forms as the spec requires** (Signal Forms are Angular 22's new default; shared controls are written so adding them later is additive), Vitest, ESLint + Stylelint, Playwright. The dev server proxies `/api` to the gateway so the browser sees one origin.

```
src/app/
├─ core/        authentication · authorization · interceptors · guards · services · models
├─ shared/      components · directives · pipes · utilities · public-api.ts     ← the shared library, imported as @erp/ui
├─ layout/      shell · navbar · sidebar · header · footer · breadcrumbs · working-context bar · user menu
├─ features/    authentication · administration/{company, branch, users, roles, financial-years, financial-periods, activity, reports, settings}
│               settings/{typography, theme, navbar, sidebar, layout, login-page, organization-defaults} · dev/ui-kit
└─ theme/       tokens · themes · customization
```

### 7.2 Design tokens and theme engine

- **Three tiers of CSS custom properties:** primitive (palettes, type scale, spacing, radius, shadow, motion) → semantic (`--erp-color-primary`, `--erp-color-surface`, `--erp-font-family`, …) → component (`--erp-button-height`, `--erp-navbar-bg`, `--erp-table-row-height`, …). Components read only component and semantic tokens, so one change restyles the whole application.
- **Theme engine:** one versioned *appearance settings* object. Effective settings = system defaults ← organization defaults ← user preferences, minus anything the administrator has locked. The engine writes a small set of seed variables in one stylesheet update and sets a few `data-*` attributes on `<html>`; hover, active and disabled states are derived in CSS. Changes apply instantly with no reload.
- **Where personalization lives: the Settings module.** One menu per area, each with a live preview:

  | Settings menu | Who uses it | Options |
  |---|---|---|
  | Typography | Every user | Font family (from a bundled list), base size, text scale, weight |
  | Theme | Every user | Light / dark / follow system; named custom themes; primary, secondary, accent, background and text colours |
  | Navbar | Every user | Colours, style, height, fixed or scrolling, top or side navigation |
  | Sidebar | Every user | Colours, style, expanded / collapsed / overlay, left or right, menu layout |
  | Layout | Every user | Content width, density, corner radius, card style, button style, table style, menu style, icon size, form-field style |
  | Login Page | Administrators | Logo, background image or colour, typography, colours |
  | Organization Defaults | Administrators | The default theme and settings everyone starts with, and which settings users are allowed to change |

  Layout and component options are curated choices rather than free numbers, which keeps every combination looking deliberate and testable. A user's own choices are saved to their account and load at the next login on any device.
- **One visual identity ([ADR 0014](adr/0014-neumorphic-glass-visual-identity.md)).** Three depth levels only: a quiet canvas; *glass* layers on it (sidebar, top bar, modals, drawers, popovers, toasts); *neumorphic* controls on those (buttons, inputs, cards, toggles, widgets). Raised means "press me", inset means "type here", flat means "read me". The primary action is a filled brand-colour button, one per view; secondary controls are raised surface. Every control keeps a hairline border and the focus ring, so depth is never the only signal. Tables, long text and form bodies are flat on a near-solid surface. At most two glass layers are stacked and nothing that scrolls or repeats is blurred. All of it is tokens (`--erp-shadow-raised`, `--erp-shadow-inset`, `--erp-glass-bg`, `--erp-glass-blur-*`, `--erp-scrim`, `--erp-canvas`).
- **Effects level:** `data-effects="full|reduced|off"` beside `data-theme` and `data-density`. `off` is opaque surfaces and plain borders, and is applied automatically for reduced transparency, increased contrast, forced colours, printing and browsers without `backdrop-filter`. The Layout menu's card, button, table and form-field styles are curated variants *inside* the identity (radius, depth), never another look.
- **Design language for every surface:** type in five roles (page title, section title, body, label, caption) with tabular figures for numbers; a 4 px spacing grid; one radius scale; motion of 120 to 220 ms that only explains a change; pointer targets of at least 24 px (44 px on touch). Lists show skeletons while loading, an empty state with an action, and inline errors with retry. Each stage gate shows that stage's screens in light and dark, at desktop and phone widths.
- **Safe colours:** users pick seed colours; the engine derives the tonal scale and computes readable foregrounds (WCAG AA). Status colours (success, warning, danger) are not user-editable. A reset always works, even if someone has made the interface unreadable.
- **The server is the authority.** Settings are validated against a typed registry of keys (type, range, allowed values, lockable). No raw CSS, no free-text font names, no external URLs; images are uploaded assets, re-encoded, PNG/JPEG/WebP only. Writes to a locked key are refused.
- **No flash:** a tiny blocking script applies the cached theme before Angular starts (an external file, so the content security policy needs no exception). The login page reads public branding from an unauthenticated endpoint. The user-level theme cache is cleared at logout, so a shared PC does not show the previous person's theme.
- **Fonts** are self-hosted variable fonts loaded on demand — no calls to external font services.
- Sizes are rem-based and layout uses logical CSS properties, so text scaling works everywhere and right-to-left is possible later without a rewrite. Printing forces light tokens and hides the shell.

### 7.3 The shared component library — `src/app/shared`, imported as `@erp/ui`

Everything a screen needs comes from here, under the `erp-` prefix.

| Group | Components |
|---|---|
| **Actions** | `erp-button` (variants, sizes, loading, icon), `erp-icon-button`, `erp-button-group`, `erp-menu-button`, `erp-action-button`, and one named component per standard action: `erp-save-button`, `erp-cancel-button`, `erp-add-button`, `erp-edit-button`, `erp-delete-button`, `erp-restore-button`, `erp-back-button`, `erp-close-button`, `erp-reset-button`, `erp-search-button`, `erp-refresh-button`, `erp-export-button`, `erp-import-button`, `erp-print-button`, `erp-approve-button`, `erp-reject-button`, `erp-save-and-new-button`; `erp-form-actions` (the standard Save / Cancel footer), `erp-row-actions` |
| **Form controls** | `erp-form-field` (label, required mark, hint, automatic error text), `erp-text-input`, `erp-password-input` (show/hide), `erp-number-input`, `erp-textarea`, `erp-select`, `erp-multi-select`, `erp-lookup` (async search), `erp-checkbox`, `erp-radio-group`, `erp-switch`, `erp-date-picker`, `erp-date-range-picker`, `erp-color-picker`, `erp-slider`, `erp-segmented-control`, `erp-file-upload`, `erp-image-upload`, `erp-search-input`, `erp-form-grid`, `erp-form-section` |
| **Data display** | `erp-data-table` (server paging, sorting, selection, row actions, loading/empty/error states), `erp-paginator`, `erp-filter-bar`, `erp-status-badge`, `erp-badge`, `erp-chip`, `erp-avatar`, `erp-card`, `erp-description-list`, `erp-tree`, `erp-permission-tree`, `erp-diff-viewer`, `erp-timeline`, `erp-tabs`, `erp-accordion`, `erp-icon`, `erp-divider` |
| **Feedback and overlays** | `erp-modal` (the one shell for every popup) and `erp-form-modal` (a record form in it) with `ModalService`; `erp-confirm-dialog`, `erp-drawer`, `erp-toast`, `erp-alert`, `erp-menu`, `erp-popover`, `erp-tooltip`, `erp-spinner`, `erp-skeleton`, `erp-progress-bar`, `erp-empty-state`, `erp-loading-overlay` — with `ConfirmService`, `NotificationService` |
| **Page scaffolding and navigation** | `erp-page`, `erp-page-header`, `erp-breadcrumb`, `erp-toolbar`, `erp-list-page` (owns Add New, row actions and the refresh after a save), `erp-placeholder-page`, `erp-error-page`, `erp-nav-menu`, `erp-nav-item` (used by the sidebar, the top menu bar and the Logout entry) |
| **Directives, pipes, utilities** | `*erpHasPermission`, `erpAutofocus`, `erpTrim`, `erpShortcut`; `erpDateTime`, `erpRelativeTime`, `erpInitials`, `erpYesNo`; shared validators, `applyServerErrors` (maps API field errors onto a form), the validation-message registry |

How they stay consistent:

- **One action registry.** Label, icon, variant, button type, keyboard shortcut, confirmation and permission action for Save, Cancel, Delete, Logout and the rest live in a single `ACTION_PRESETS` map. `erp-save-button` is a thin component over `erp-button` that reads its preset, so changing "Save" changes it on every screen.
- **Permission-aware buttons.** An action button takes a permission and applies one policy for "not allowed" (hidden, switchable to disabled with a tooltip), implemented once. The library receives a permission checker through a token, so it never touches HTTP or application state.
- **One form-control base.** Every input extends one base that implements `ControlValueAccessor` and exposes the control's touched, invalid, error and required state as signals. That is what makes validation messages appear on submit in a zoneless, OnPush application. `erp-form-field` renders messages from one central registry, so no feature writes error markup.
- **One vocabulary.** The same input names everywhere — `variant`, `size`, `disabled`, `loading`, `readonly`; outputs named as events (`saved`, `closed`). No `color`, `class` or `style` inputs, and no CDK or Aria type in any public API, so a component's internals can be replaced without touching its users.
- **Tokens only.** No colour, size, shadow or spacing literal inside a component.
- **Accessibility built in.** Keyboard and ARIA behaviour comes from Aria/CDK primitives; every component has an automated axe check.
- **One way to show a record ([ADR 0015](adr/0015-modal-first-record-forms.md)).** Create, Edit and View open the shared modal over the list; there are no create or edit pages. A feature supplies its form component and a definition (`defineRecordModal`); the library owns presentation, sizing, focus, the unsaved-changes question, the footer and the animation. Size is `auto` by default: fields register a weight and the modal resolves to `sm` (up to about 4 fields, one column), `md` (5 to 8, two columns), `lg` (9 to 16) or `xl` (more, or tabs and line grids) before its first paint, capped by the viewport, a full-screen sheet on a phone; `fullscreen` is explicit, for records such as a purchase order. Escape, the close button and browser Back share one path that asks before discarding changes. View and Edit are linkable through the list's query parameters (`?view=<id>`, `?edit=<id>`).
- **Definition of done** for each component: an entry in the living UI kit (a development-only route showing every variant and every state — rest, hover, focus, pressed, disabled, loading, read-only — in light and dark, at each effects level and in compact), a unit test, and an axe check.
- **Built just in time.** Each stage builds the components it needs (see §9), not all of them up front.

What a feature screen looks like as a result:

```ts
// companies/company.modal.ts — the definition the list page and deep links use
export const companyModal = defineRecordModal({
  component: CompanyForm,
  titles: { create: 'Add company', edit: 'Edit company', view: 'Company' },
  saveAndNew: true,                       // size is 'auto' unless stated
});
```

```html
<!-- companies/company-form.html — one form for create, edit and view -->
<erp-form-modal [form]="form" (save)="save($event)" permission="administration.basic.companies.company.create">
  <erp-form-grid>
    <erp-text-input label="Company name" formControlName="name" />
    <erp-select label="Country" formControlName="country" [options]="countries" />
  </erp-form-grid>
</erp-form-modal>
```

```html
<!-- companies/companies.html — the list; Add New opens the popup, a save refreshes the table -->
<erp-list-page title="Companies" [recordModal]="companyModal" [rows]="companies" />
```

### 7.4 Making "shared only" a rule the build enforces

| Check | Effect |
|---|---|
| Public API | Features import from `@erp/ui` only; deep imports into the library's folders are a lint error. |
| Restricted imports | `@angular/cdk`, `@angular/aria` and the icon package may be imported only inside `shared/`. This is the rule that matters most. |
| Template rule | Native `<button>`, `<input>`, `<select>`, `<textarea>`, `<table>`, `<dialog>` and inline `style=` are errors anywhere outside `shared/`. |
| Route rule | A feature route whose path ends in `new`, `create`, `add` or `edit` is an error: records open in the shared modal. |
| Stylelint | Colour literals, raw font sizes, shadows, z-index values, `border-radius`, `filter`, `backdrop-filter` and transition or animation times are errors outside `theme/`: they must be tokens. |
| Boundaries | `shared/` cannot import from features; a feature cannot import another feature's internals. |
| Escape hatch | A disable comment with a written reason — visible in review. The rules are also written into `CLAUDE.md` and `docs`. |

### 7.5 Core and layout

- **Core:** auth service and in-memory token store; silent session restore at startup; interceptors for the bearer token (single-flight refresh on 401), the working-context headers (company, branch, financial period), error mapping and correlation id; guards for authenticated, guest, forced password change, permission and a required working context; permission store, working-context store, navigation service.
- **Main menu order:** the business modules first (Administration, then future modules, each grouped by its four sections), then the **Settings** module with its personalization menus, and **Logout always last**. Logout keeps that position in every variant — expanded sidebar, collapsed sidebar (icon with tooltip), top menu bar and the mobile overlay — and ends the session on the server before returning to the login page.

  ```
  Administration
     Basic      Company · Branch · User · Role
                Financial Management: Financial Year · Financial Period
     Activity   Activity Log
     Report     (to be defined)
     Settings   (to be defined)
  Settings
     Typography · Theme · Navbar · Sidebar · Layout · Login Page · Organization Defaults
  Logout
  ```
- **Layout:** a top bar with logo, the working-context bar, light/dark toggle and a user menu (profile, change password). The context bar shows company, branch, financial year and financial period as compact chips on the glass bar; a value with a single option is plain text, and on a phone one button opens a sheet. Changing the company reloads its branches, years and periods; if the selected period is not available in the new context, the bar asks for one. The shell is a CSS grid whose areas switch by `data-*` attributes; one navigation model renders as a side tree or a top menu bar. Below tablet width, position preferences give way to a mobile layout.

---

## 8. Backend standards applied everywhere

| Area | Standard |
|---|---|
| Responses | One contract: success returns the resource, lists return a standard `PagedResult<T>` (items + paging), failures return RFC 9457 problem details with a stable machine-readable `code`, a `traceId` and per-field `errors`. Correct HTTP status codes throughout. |
| Errors | One global exception handler; expected failures travel as `Result` values, not exceptions |
| Validation | FluentValidation in the handler pipeline; field errors map straight onto Angular form controls |
| Lists | Paging, whitelisted sorting and typed filters on every list endpoint |
| Versioning and docs | URL versioning (`/api/v1/…`); OpenAPI documents with Swagger UI in Development and Testing |
| Logging | Serilog structured logs with service, environment, correlation id, user and company; secrets are never logged |
| Configuration | `appsettings.json` + `appsettings.{Development,Testing,Production}.json` with no secrets; secrets from user-secrets in Development and environment variables elsewhere; options validated at startup so a missing value fails fast. Angular receives no secret of any kind |
| Security | HTTPS everywhere, HSTS in production, security headers and CSP at the gateway, forwarded headers trusted from the gateway only (so the real client IP is logged), parameterised queries only, upload validation by content, rate limiting, least-privilege database roles |
| Concurrency and time | Async end to end; stale edits return a conflict; UTC everywhere through `TimeProvider` |

---

## 9. Stages

Each stage ends with a verification gate; I then stop and show you the result. Tests are written inside every stage, not saved for the end.

| # | Stage | Delivers | Gate |
|---|---|---|---|
| **1** | Architecture and solution skeleton | `git init -b main`, repo tooling, pinned SDK, packages and tools; the full .NET solution wired per §1.3 with empty but compiling layers; gateway routing; error contract, exception handling, logging, correlation, forwarded headers, health, versioning, Swagger; architecture tests; Angular workspace with path aliases, the lint rules of §7.4 and the dev proxy; `docs/architecture.md` and the first ADRs | Everything builds; four services and the UI start; health is green through the gateway; architecture tests pass |
| **2** | Database design and foundation | PostgreSQL started; roles, `mainDB`, `activitylog` and test databases; base entities, interceptors, conventions, named filters, the three-state org context and the write guard; outbox, activity capture and the dispatcher; a minimal Audit ingestion endpoint, so an event written in `mainDB` already arrives in `activitylog`; three DbContexts with initial migrations; `DbMigrator` and seeds (system user). Frontend: design tokens, theme-engine core (light/dark), first shared components (`erp-icon`, `erp-button` and all action buttons, `erp-card`, `erp-alert`, `erp-spinner`) and the UI-kit route. **Addendum (ADR 0014, 0015):** the look signed off on `docs/design/preview.html`; the glass and neumorphic tokens and the effects level; the Stage 2 components restyled; `erp-skeleton`; the modal core (`ModalService`, `erp-modal`, sizing, unsaved-changes guard, `erp-confirm-dialog`) | Schema test proves the eight columns on every table; privilege test proves each role is confined; an outbox event reaches the activity log; UI kit renders in light and dark; a raw `<button>` in a feature fails lint. Addendum: every modal size, the stacked confirm and the dirty guard work in the UI kit by keyboard alone, in light and dark and at each effects level; a `<dialog>` or a `new`/`edit` route in a feature fails lint |
| **3** | Authentication, JWT and the authorization engine | Users, sessions, refresh tokens; login, refresh with rotation and re-use detection, logout, me, change password; signing keys, discovery and JWKS; JWT validation in every service; lockout and rate limiting; bootstrap administrator. Also the engine everything later depends on: catalog tables and manifests, the evaluator, security snapshot, change feed, `[HasPermission]` with deny-by-default. Auth events flow into the activity log | Integration tests for the whole token life cycle; the spec's precedence table as evaluator tests; a snapshot change reaches another service within seconds |
| **3B** | Working-context foundation (inserted 2026-12-09; backend only) | `CompanyEntity`, `BranchEntity`, `FinancialPeriodEntity`, `BranchFinancialPeriodEntity`; `OrgContext` with the financial period and the user's assigned branches; the column, composite-key and index conventions; the revised `Branch` filter; write guards for branch and period; the posting guard (a decorator and a `SaveChanges` check with a period lookup); named activities raised by an entity; `financial_period_id` through the activity pipeline and `activity_logs`; a sample transactional table in the persistence tests' schema | The schema test proves the columns, keys and indexes; guard tests prove stamping, refusal without a branch or period, refusal in Draft, Closed, Locked and inactive periods and outside the dates, and that a close waits for a write in flight; a period-scoped change reaches `activitylog` with its period; every earlier test still passes |
| **4** | Login page and UI foundation | Shared components wave 2 (form field, text and password inputs, checkbox, toast, menu, tooltip, avatar, empty state, page scaffolding; `erp-form-modal`, `erp-form-grid` and `erp-form-section`, with fields registering their weight for modal sizing); the shell's sidebar and top bar as glass layers; auth core in Angular; application shell with the main menu from `me/navigation` (modules, then Settings, then Logout last) and the working-context bar (company, branch, financial year and period selectors, with every state in the UI kit; `erp-select`, `erp-popover` and `erp-status-badge` move here from Stage 5); login page (logo, username or email, password with show/hide, remember me, inline validation and error messages, branded background, light and dark, responsive); forced change-password page; the Settings module with first versions of its Theme and Typography menus (light/dark, primary colour, font size) saved per user; public branding endpoint | Browser walkthrough; e2e login and logout test; refresh and logout behaviour across two tabs; responsive check at desktop, tablet and phone; axe checks; the context bar in each state, in light and dark, by keyboard alone |
| **5** | Administration module | Companies and Branches (Administration service); Users and Roles (Identity service); assigning companies, branches and roles to users; list, create, edit, detail, activate/deactivate, soft delete and restore — every endpoint guarded from its first commit; company/branch replica in Identity; every create, edit and detail in the shared record modal, linkable with `?view=` and `?edit=`; shared components wave 3 (data table, paginator, filter bar, select, multi-select, lookup, tabs, drawer, status badge, description list, row actions, list page, `defineRecordModal`); the four sections in navigation, with placeholders for the undefined ones. For the working context: the context middleware with `[RequireOrgContext]` and `[RequireBranch]`; the company and branch scope in the security snapshot; `user_working_contexts` and `/api/v1/me/working-context` for company and branch; the Angular working-context store, interceptor, guard and selection dialog; the context-change activities; the Financial Management menu level; a time zone on Company | Integration tests per endpoint group; e2e CRUD for all four screens; the generic cross-company and cross-branch test; the context survives sign-out and a second browser; two tabs work in two companies |
| **5B** | Financial Management (inserted 2026-12-09) | `financial_years` and `financial_periods` per company, overlaps refused by the database too; the Draft → Open → Closed → Locked life cycle and reopening with a reason; their endpoints; the Financial Management menu with the actions open, close, lock, reopen and reopen locked; `[RequireFinancialPeriod]`; year and period in the working context and the header; the life-cycle activities; the Financial Year and Financial Period screens in the record modal; `erp-date-picker`; the period replica for future services | The life cycle as unit tests; each transition refused without its permission; overlaps refused by the handler and by the database when two saves race; posting refused against real periods; every life-cycle action in `activitylog` with old and new values, checked with `psql`; end to end: create a year with monthly periods, open, close, reopen with a reason, switch period in the header; screenshots |
| **6** | RBAC and permission management | Role permission matrix across all levels and actions; users assigned to each role; direct user grants and denies with reasons; effective-permission and source view (inherited / direct / denied); the anti-escalation safeguards; menus, routes and buttons updating live; `erp-tree`, `erp-permission-tree`; permission editing in the `fullscreen` modal; the financial-period actions in the matrix | A permission changed in one session takes effect in another without re-login; a hidden action called directly returns 403; an administrator cannot grant what they do not hold, `reopen-locked` included |
| **7** | Activity logging | Query API; delivery hardening (pause on outage, parking, re-queue, lag monitoring); full coverage of explicit events and display labels; Activity Log screen with filters, detail (a View modal), old/new comparison and record history; user activity tab; a financial-period filter and column, the history of one year or period, context changes shown as "from … to …"; `erp-date-range-picker`, `erp-diff-viewer`, `erp-timeline` | Stop the Audit service, make changes, restart it: every event arrives; UPDATE and DELETE on the log are refused; no secret appears in any row; filtering by a period returns exactly its entries |
| **8** | UI/UX personalization | The complete Settings module: Typography, Theme, Navbar, Sidebar and Layout menus with live preview, including the effects level, radius and depth; Organization Defaults (administrator defaults and locks); Login Page customization with logo and background upload; custom themes; preferences load at login; `erp-color-picker`, `erp-slider`, `erp-segmented-control`, `erp-image-upload` | Preferences survive logout and a second browser; locked settings are refused by the server; contrast guard and reset work |
| **9** | Hardening and client demonstration | Full regression, the whole working-context matrix included; complete e2e suite; security checklist; demo data (a company with two branches and a financial year of twelve periods in mixed states); local run and deployment notes; a demo script for the client that covers the header context and the period life cycle | All suites green; the demo script runs end to end |

**One sequencing adjustment to the spec's nine steps.** What the client *sees* at each stage is unchanged, but two engines are built earlier than their screens: the authorization engine in Stage 3 (the Administration screens of Stage 5 and the menu of Stage 4 already need it) and the audit pipeline in Stage 2 (so every handler written from Stage 3 on is captured). Stage 6 and Stage 7 then add the management screens and hardening instead of retrofitting security and logging into finished code.

**Two stages inserted on 2026-12-09.** Stage 3B builds the working-context foundation before any further module code, so every table, handler and screen written afterwards carries company, branch and financial period from its first commit. It starts once Stage 3 is committed, because both change the same files. Stage 5B adds Financial Management after the Administration module, whose companies, branches and user access it needs. Until a business module exists, the refusal of a transaction in a closed period is proven by tests on a sample table, not shown on a screen.

No further business module is started after Stage 9 without client approval.

---

## 10. Testing

| Level | Tooling | Covers |
|---|---|---|
| Unit (.NET) | xUnit v3, Shouldly, NSubstitute | Domain rules, the permission evaluator, token rotation and re-use, validators, appearance merge and locks, the secrets scrubber |
| Architecture | NetArchTest, banned-API analyzer | Layer and service boundaries; every endpoint declares its access rule; no parameterless filter bypass |
| Integration (.NET) | `WebApplicationFactory` against real local `mainDB_test` / `activitylog_test`, reset with Respawn and re-seeded (no Docker, so no Testcontainers) | Auth flows, authorization matrix, soft delete and restore, audit columns, company and branch isolation on reads and writes, the posting guard and the period constraints, outbox atomicity, ingestion idempotency, log immutability, schema and privilege checks |
| Unit (Angular) | Vitest + axe | Every shared component, stores, guards, interceptors, the theme engine |
| End to end | Playwright | Login and multi-tab refresh, the Administration screens, the working context in the header, the financial year and period life cycle, live permission change, activity log, theme persistence |

## 11. How each stage is verified end to end

1. `scripts/test-all.sh` — `dotnet test` for the solution, then `npm run lint` and `npm test` in `company-erp-ui`.
2. `scripts/dev/run-all.sh` starts the gateway, the three services and `ng serve`; health is checked through `https://localhost:7100/health/ready`.
3. I open the application in the built-in browser and walk the stage's flow myself, including the failure paths, with screenshots at desktop, tablet and phone widths.
4. Database claims are checked with `psql` against the real schema, not the model.
5. Playwright runs the flows added in that stage.
6. You get a short stage report: what was built, what was verified and how, and anything left open.

## 12. Assumptions I will build on unless you say otherwise

None blocks Stage 1, and each is cheap to change at the stage where it first appears.

1. **Display name.** The interface shows "Company ERP" until a company exists. After that the login page and browser title show the first-created (primary) company's name, and the header shows the company the user is working in.
2. **Organization model.** One organization. Users and roles are global, and a user's permissions apply in every company and branch they are assigned to. The data model and the evaluator already accept a company or branch on a role assignment, so "Accountant in company A, viewer in company B" would later be a screen change, not a redesign.
3. **Bootstrap administrator.** A protected *System Administrator* role granted at every module, and one initial admin user who must change the password at first login. The initial password comes from a local secret, never from the repository.
4. **Baseline fields** for Company, Branch and User are those in §2.3 until the client finalises them.
5. **Permission details.** A `Restore` action is added to the nine listed. Activate/deactivate falls under `Edit`. Managing a user's roles, direct permissions and company/branch access is its own page-level permission, separate from editing the user's profile; likewise a role's permissions. A page appears in the menu when the user can View it; other actions are checked on their own, with no hidden prerequisite.
6. **Privilege safeguards.** An administrator cannot grant a permission they do not hold, nor assign a company or branch they cannot access. Because roles are shared across the organization, editing a role's permissions is a permission to give only to centrally trusted administrators.
7. **Placement.** The Activity Log screen sits at Administration → Activity. Administration → Report and Administration → Settings are empty placeholders until the client defines them. All personalization sits in the new Settings module.
   **How I read your Settings and Logout instruction:** Settings is a top-level module that lists its seven personalization menus directly — it does not get the Basic / Activity / Report / Settings sections, because that rule is for business modules. Logout is the last entry of the main menu itself, after Settings, not an item inside Settings. Say so if you meant either differently.
8. **Security defaults** (all configurable): access token 10 minutes; session 8 hours idle, or 30 days with "remember me"; lockout after 5 failures for 15 minutes; minimum password length 10.
9. Usernames and email addresses are unique across the whole system. Uploads are stored on the server's file system in a configured folder.
10. **Two exemptions from "every table has the eight columns"**, for sign-off: EF's own migration-history table, which the framework owns; and the outbox, which has the columns but whose delivered rows are physically purged after a retention period, because the durable record is the activity log.
11. **Financial periods and the working context** (amendment of 2026-12-09): the business rules R1 to R16 in [`implementation-plan-financial-context.md` §7](implementation-plan-financial-context.md#7-business-rules-i-will-build-on-unless-you-say-otherwise), accepted with the amendment as working assumptions. Among them: menu labels are singular (Company, Branch, User, Role); nobody writes into a Draft, Closed or Locked period; reopening needs a reason, and reopening a Locked year or period needs a permission of its own.

## 13. Open questions for the client

For the Stage 5–9 reviews; none changes Stage 1–4.

| Question | Affects |
|---|---|
| Should a role be assignable per company or branch, or is global enough? | Role-assignment screen (Stage 5–6) |
| Must a user be able to View a page before any other action on it works? | Evaluator rule (Stage 6) |
| Is appearance set once for the organization, or per company? Which company's branding shows before login when there are several? | Stage 8 |
| How long must activity logs be kept? | Retention and partitioning (Stage 7) |
| Is a second language needed, including right-to-left? | Design system and all screens |
| What is the production server's operating system, and where does TLS terminate? | Deployment notes (Stage 9) |
| The financial-period rules R1 to R16 of the amendment, above all: may accountants post adjustments into a Closed period (R5)? Can a period's status differ per branch (R10)? Must periods be closed in order (R8)? | Stage 5B; the Finance module |
| Does a company's financial year always follow the calendar (January to December)? Every company is now made with the current calendar year, Open, and an Open year's days cannot be changed or deleted, so a company whose year starts in another month has no way to replace it ([0036](adr/0036-a-company-starts-with-its-current-financial-year.md)). The answer is probably a setting of the company for the month its year starts. | Company settings; the default year |

## 14. Main risks and how the plan handles them

| Risk | Handling |
|---|---|
| Design-system scope (about 75 components) | Built just in time per stage; curated options; the date picker — the hardest widget — has a token-styled native input as fallback |
| Refresh rotation logging out real users | Cross-tab single-flight plus a server-side leeway |
| Stale permissions across service instances | Pull-based change feed, highest version wins, fail closed |
| Cross-company leakage through writes, raw SQL or background jobs | Three-state context, write guard, banned APIs, one generic cross-company test |
| Activity events lost or wrongly attributed | Same-transaction outbox, ids captured after insert, an outage is not treated as a bad event |
| Identity and Administration drifting into a distributed monolith | No cross-schema grants, replica with a rebuild path, Contracts limited to records and constants, architecture tests |
| Drifting onto .NET 11 packages | Central package management, pinned SDK and local tools, lock files |
| A transaction slips into a period while it is being closed | The posting guard reads the period with a share lock in the writing transaction, so the close waits for writes in flight; a two-connection test proves it (Stage 3B) |
| A branch or period reference that crosses companies or services | Composite keys hold company, branch and period together; other services reference replicas with the same ids, never another schema ([ADR 0016](adr/0016-working-context.md)) |

## 15. Packages (versions checked against the registries today)

| Side | Packages |
|---|---|
| .NET runtime | `Microsoft.EntityFrameworkCore` 10.0.16 · `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 · `EFCore.NamingConventions` 10.0.1 · `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16 · `Microsoft.Extensions.Identity.Core` 10.0.16 (password hasher only) · `Microsoft.AspNetCore.OpenApi` 10.0.16 · `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 · `Asp.Versioning.Mvc` + `.ApiExplorer` 10.2.1 · `Asp.Versioning.OpenApi` 10.2.3 · `Yarp.ReverseProxy` 2.3.0 · `FluentValidation` 12.2.0 · `Serilog.AspNetCore` 10.0.0 · `Microsoft.Extensions.Http.Resilience` 10.x · `UAParser` 3.1.47 |
| .NET tests and tools | `xunit.v3` 4.0.4 · `Shouldly` 4.3.0 · `NSubstitute` 6.2.0 · `Microsoft.AspNetCore.Mvc.Testing` 10.0.16 · `Respawn` 7.0.0 · `NetArchTest.Rules` 1.3.2 · `Microsoft.CodeAnalysis.BannedApiAnalyzers` · `dotnet-ef` 10.0.16 |
| Angular runtime | `@angular/*` 22.3.2 · `@angular/cdk` 22.3.2 · `@angular/aria` 22.3.2 · `@lucide/angular` 1.89.0 (icons, wrapped by `erp-icon`) · `@fontsource-variable/*` (self-hosted fonts) |
| Angular dev | `angular-eslint` 22.8.0 · `eslint` · `stylelint` 18.2.0 · `vitest` (CLI default) · `@playwright/test` 1.65.2 · `axe-core` |

Exact patch versions are locked in `Directory.Packages.props` and `package-lock.json` when Stage 1 runs.

## 16. Working conventions

- **Git:** a single `main` branch. I commit at each stage gate when you give the go-ahead and push to that same branch once you give me a remote. No extra branches. This rule is also recorded in the project memory and `CLAUDE.md` as the first action after approval.
- **Two things need you:** trusting the HTTPS development certificate (macOS asks for your password; I will give you the one-line command), and a GitHub repository if and when you want the code pushed.
- Secrets never enter the repository; `docs/configuration.md` lists every required key with placeholder values.
- Architectural decisions are recorded as short ADRs under `docs/adr/` as they are made.

---

## Appendix: changes made while building

The plan above is kept as approved, with the amendment of 2026-12-09 folded in. These are the places where building a stage taught something and the result differs, each with its reason (decision records in `adr/`).

| Stage | Plan said | Built | Why |
|---|---|---|---|
| 2 | `id BIGINT` identity columns | A per-schema HiLo sequence (`id_hilo`, from 1000, step 10); `activity_logs` keeps an identity column | The activity event is written in the same `SaveChanges` and must carry the real id; see [0011](adr/0011-ids-from-a-per-schema-hilo-sequence.md) |
| 2 | Typed event batches | Events travel as raw JSON; the receiver validates each and answers per event, matched by position | One malformed event must not condemn its neighbours; see [0012](adr/0012-activity-events-are-raw-json-judged-one-by-one.md) |
| 2 | Integration tests reset the databases with Respawn | The persistence tests truncate the tables of their own scratch schema; the service tests create uniquely named rows and reset nothing | The seeded data and the other schemas are never touched, no extra dependency is needed, and the real databases are still used |
| 2 | Theme engine core: light and dark | Also density and a brand colour with a guaranteed-readable palette | Light, dark and compact are the plan's own definition of done for a component; the brand colour proves the token design before Stages 4 and 8 depend on it ([0013](adr/0013-design-tokens-and-the-theme-engine.md)) |
| 2 | `erp-button-group`, `erp-menu-button`, `erp-row-actions` with the action buttons | Not built yet | They need the menu and the table (Stages 4 and 5) |
| 2 | Action presets carry shortcut and confirmation | Label, icon, variant, type, icon-only | The shortcut directive and `ConfirmService` do not exist yet; added with the things that read them |
| 2 | CDK and Aria in the Stage 2 dependencies | Not installed yet | No Stage 2 component needs them; lint already confines them to `shared` |
| 2 | Shared library may use style literals (Stage 1 lint) | The library is held to the token-only rule too | A theme change must never miss a component |
| 3 | `users.authz_stamp` and `roles.authz_stamp` mark who changed | A change-feed table, `authz_changes`, filled by watching every save; the cursor is the database's transaction horizon | A handler cannot forget to stamp, and a cursor of "last id seen" can skip a change that commits out of order ([0021](adr/0021-propagating-permission-changes.md)) |
| 3 | Snapshot carries company and branch scope; `user_roles` carries company and branch; `user_org_access` and the organization replicas | Not built; the snapshot has no scope yet | There are no companies or branches until Stage 5; the working-context decision ([0016](adr/0016-working-context.md)) adds scope to the snapshot when they exist |
| 3 | Tables `permissions`, `role_permissions`, `user_permissions` | `permission_entries`, `role_grants`, `user_permission_rules` | The analyzer forbids type names ending in "Permission", and the new names say what the rows are ([0020](adr/0020-the-permission-catalog-and-the-evaluator-as-built.md)) |
| 3 | Other services use `AddJwtBearer(Authority = Identity)` | The metadata and keys are served on Identity's internal port and fetched through the internal client with the API key | The gateway has no route to `/internal/**` by design; the keys are public but their address is not ([0018](adr/0018-access-tokens-and-signing-keys.md)) |
| 3 | Sessions last 8 hours idle, or 30 days with "remember me" | Also an absolute maximum (24 hours; 90 days) and a 10-second allowance for a duplicate refresh | A stolen cookie must not be renewable for ever; a second tab must not look like theft. Assumed values for the client to confirm ([0019](adr/0019-sessions-refresh-tokens-and-sign-in.md)) |
| 3 | Endpoints `/me`, `/me/permissions`, `/me/navigation` | `/me` and `/me/permissions`; `/me/navigation` in Stage 4 | The navigation exists to build the menu, which is Stage 4 |
| 3 | (not in the plan) | An hourly housekeeping job in Identity | The change feed, spent refresh tokens and ended sessions only grow; the activity log is the durable record |
| 3B | `OrgContext` gains the period and the user's assigned branches | Also a value that says which branches the user may use (all, a list, none); when it is not stated, branch data is refused instead of guessed | "All" would leak and "none" would hide the fault ([0022](adr/0022-the-working-context-foundation-as-built.md)) |
| 3B | The posting guard reads the period row with a share lock in the writing transaction | The same, and when a save has no transaction the save opens one and finishes it | A lock taken outside the writing transaction is released before the rows are written, so a close could slip in between |
| 3B | A period lookup interface | One contract, `IFinancialPeriodRecord`, which the service's period entity implements and its DbContext names; the platform reads it (status stored as text) | Administration's table and another service's replica then need no code of their own |
| 3B | The company column is indexed only where a key covers it | Every company-scoped table has an index on `company_id` | The `Company` filter is on every query; the composite keys lead with the branch or period |
| 4 | Access token held in memory; refresh "proactive and reactive" | Refresh on use only: before a call whose token is about to expire, and once after a 401. No timer | A timer would renew for ever in a tab nobody is using and defeat the server's idle timeout; see [0023](adr/0023-the-angular-session.md) |
| 4 | Cross-tab single-flight refresh | A Web Lock around the refresh, a `BroadcastChannel` for sign-in and sign-out, and a check that a refresh answers for the same user | Also covers somebody else signing in on the shared cookie, which a lock alone does not |
| 4 | Settings menus: Typography (family, size, scale, weight) and Theme (light/dark, colours) | Typography is the text size only (four steps); Theme is light/dark/system, a brand colour from the presets, and the effects level | The first versions the plan asked for; the rest is Stage 8. Saved per user on the server, applied live, previewed before saving ([0024](adr/0024-the-menu-preferences-and-appearance.md)) |
| 4 | `erp-segmented-control` and `erp-radio-group` in Stage 8 | Built in Stage 4 | The Theme and Typography pages need them (mode, text size, brand colour swatches) |
| 4 | Sidebar expanded, collapsed or overlay | Expanded beside the page, and a drawer on tablet and phone; the collapsed icon rail is Stage 8 (Sidebar menu) | The collapsed rail needs the Sidebar setting and a flyout for menus with several pages |
| 4 | Company/branch switcher and a financial year and period selector in the header | The bar, with every state, built; its store is a stub that says "no company yet" | There are no companies until Stage 5 and no periods until 5B; the bar and the store's shape do not change when they arrive ([0016](adr/0016-working-context.md)) |
| 4 | Menu entries for screens that do not exist | The server lists them from the catalog; the router shows a placeholder named after the entry | The menu is complete from the first stage; a screen replaces its placeholder by adding a route |
| 4 | (not in the plan) | `permission_nodes.is_personal`, `administration.user_preferences`, `GET /public/branding`, and a development-only `create-user` command of the migrator | Personal Settings pages need no grant; preferences need a table; the sign-in page needs branding; the end-to-end tests need people to sign in as, and no create-user API exists until Stage 5 |
| 4 | Playwright for end-to-end tests | The Google Chrome on the machine (`channel: 'chrome'`), no downloaded browsers; tests in `e2e/*.e2e.ts` so Vitest never picks them up | Nothing to download, nothing to keep up to date; one runner for each kind of test |
| 4 | The system-status page is the home page (Stage 1) | It moved to `/dev/system-status` | The application now opens on the sign-in page and then the home page |
| 5 | Menu entries Companies, Branches, Users and Roles; the access and permissions pages have routes | Company, Branch, User and Role, as the client listed them; the access and permissions pages have no route: they are tabs of the user's and the role's record | They are parts of a record that opens in the modal ([0028](adr/0028-records-open-in-the-modal-from-the-address.md)), not places to go to; they stay in the catalog so that permission can be given for them apart from editing the record |
| 5 | A section appears in the menu once it holds a page | Report and Settings of Administration are listed as "to be defined" | The client sees the four sections of the module from the first screen; the entry goes when the menus are defined |
| 5 | `has_all_companies_access` "for the bootstrap administrator" | Given by the seed to the initial administrator and by the development command `create-user --all-companies`; no endpoint gives or takes it | Nobody should be able to give themselves every company from the application ([0029](adr/0029-people-roles-and-access-as-built.md)) |
| 5 | `company_id` and `branch_id` columns on `user_org_access`, `org_branches` and `user_working_contexts` | `org_company_id`, `org_branch_id` and `working_company_id` | The table standard reserves `CompanyId` and `BranchId` for rows a company or branch owns, and an architecture test enforces it |
| 5 | A foreign key from `branches.company_id` to `companies` | None | With one, EF Core filled the not-yet-stamped key from a sequence; the middleware, the write guard and the company filter keep the column right ([0030](adr/0030-companies-branches-and-the-working-context-as-built.md)) |
| 5 | A person's access is saved with the profile | Profile first, then access, each with the version the last answer gave; a person has one version for both ([0029](adr/0029-people-roles-and-access-as-built.md)) | The roles and companies live in other tables, so the version has to be the person's own row |
| 5 | `erp-lookup` used for assigning companies | Built and in the UI kit, but no Stage 5 screen uses it: the lists are short, and `erp-multi-select` does the roles and branches | The first screen with a list too long to hold will use it |
| 5 | (not in the plan) | `[IgnoreOrgContext]` on `/me`, change-password, preferences and the working-context endpoints; the sign-in page shows the first company still in use as the organization's name | A tab that holds a company that has since gone must be able to repair itself; plan assumption 12.1 |
| 5B | The reopen action takes one permission | `reopen` and `reopen-locked`, chosen by the status of the record: the endpoint needs a signed-in person and the handler requires the one the status needs | Reopening a locked year is given to fewer people than reopening a closed one ([0031](adr/0031-financial-years-and-periods-as-built.md)) |
| 5B | A move the status does not allow has a code of its own | It is 409 `conflict.stale_record` | A screen that offers Open for a year that is already open is out of date; it reloads the record |
| 5B | The header offers periods that are active and not Draft | Also: their year is active, live and not Draft; the check on a request that carries a period is the narrower one (the period itself) | A period in a year that cannot take work is not worth offering; the posting guard reads the period row |
| 5B | (not in the plan) | `status_changed_by_name` on years and periods; Draft years delete their periods with them and restoring brings them back; periods are added or changed only while their year is Draft or Open | Administration cannot read user names; a Draft year is "never opened", so its periods go with it |
| 5B | `erp-date-picker` (a calendar built on the CDK) | A token-styled native `<input type="date">` in the shared component, with date helpers that never touch a time zone | The plan allows this fallback: the keyboard, the calendar and the order of day, month and year come from the browser and pass axe in both themes |
| 5B | The period copy for future services is built on the Stage 5 kit | Years and periods are queued only for destinations that subscribe (`Outbox:Destinations:<name>:Entities`); `republish` still resends companies and branches only | No service stores the copy yet; the first one teaches `republish` the rest |
| 6 | A person's direct grants and denials are managed on the user screen | A **Permissions** tab on the user (rules given directly, each allow or take-away; a take-away needs a reason that is kept) with an **Effective permissions** view; they take effect at once and do not move the person's version | The effective view comes from the evaluator's own decisions with their source, and a test proves it equals the person's permission list in the snapshot ([0032](adr/0032-permission-management-as-built.md)) |
| 6 | The permission matrix is the `erp-permission-tree` | A treegrid (rows for every node at every level, columns for every action) in a full-screen modal, with the cascade rules as pure functions; `erp-tree` is built too | The ARIA treegrid is the pattern for a grid with levels; a modal of its own keeps the record modal rule ([0015](adr/0015-modal-first-record-forms.md)) |
| 6 | Anti-escalation: nobody grants what they do not hold | Also: a role that already grants more than the caller holds is read-only to them; lifting a denial counts as giving; a denial that would leave nobody able to administer is refused; nobody denies themselves the permission to manage access | The conservative reading of plan assumption 12.6 |
| 6 | (not in the plan) | The tab headings inside record modals are one level under the modal's own (a heading-order check in the browser found the Stage 5 access tab skipping a level) | axe in the real page found what the unit checks could not |
| 7 | Activity log paged by cursor ("older / newer") | As planned, with the cursor made of the time and the id and entries ordered by when the thing happened, so a late-delivered event takes its place in time | An offset would skip or repeat entries while the log is written to; the screens tolerate a late event ([0033](adr/0033-activity-log-queries-and-delivery-as-built.md)) |
| 7 | Results limited to the viewer's company and branch scope | One rule (`ActivityScopeRule`) for the list, an entry, a record's history and a person's activity; an entry outside the scope is 404, never 403; a company's own entries carry its id as their company and a branch's its own as their branch | Before this, a company's tax number and address were readable by every viewer who held the permission |
| 7 | The Audit service is behind when an event is parked or old | Every outbox service reports its backlog every 30 seconds (and on a material change) to a status table in Audit; `behind` after anything parked, an oldest event older than five minutes, or three minutes of silence; parked events are put back with an internal endpoint and `scripts/ops/requeue-outbox.sh` | The Activity Log screen has to say when an expected entry is only late |
| 7 | UPDATE and DELETE on the log are refused | Also TRUNCATE, by the same trigger, for the owner role too; privilege and trigger are proven separately | One statement could otherwise empty the table |
| 7 | Entries show the name of what an id points to | Every entry carries `labels.record` and, where the writer knew them, the names of the company, branch and period and of the values behind ids; descriptions read "Deactivated user 'linus'" with the person in a column of their own | The screens read names without asking another service |
| 7 | `erp-date-range-picker` (a calendar built on the CDK) | Two token-styled native date fields in the shared component, with preset chips | The same fallback as `erp-date-picker` (Stage 5B) |
| 7 | (not in the plan) | `erp-keyset-paginator`, `injectKeysetQuery` and `erp-disclosure`; every list tells a person who may not add records what the empty list means instead of telling them to add one | The screen needed them; the first was a wording bug of Stage 5 |
| 8 | Organization defaults say which settings people may change | Every setting can be locked except text size and effects, which are never lockable (a default value for them is fine) | They are how some people can read the screen or stand to use it ([0034](adr/0034-personalization-as-built.md)) |
| 8 | Login images are re-encoded; PNG, JPEG and WebP only | Judged by their bytes (signature, structure, every checksum, the header's size) and served unchanged; nothing is re-encoded, resized or stripped | No image library with an acceptable licence is on the approved list; a strict reader that never runs the bytes is the smaller risk |
| 8 | The contrast guard refuses unreadable colours | Also: a background colour decides the theme (the mode is then ignored) and mid-grey backgrounds are refused, because coloured text cannot reach 4.5:1 there; a failing set is never painted and Reset always works | The engine keeps the last safe set; the Settings screens show the ratio and the advice |
| 8 | Custom themes: save, apply, delete | Applying copies the theme's values into the person's own settings (so changing or deleting a theme never moves a screen under somebody); an administrator can publish organization themes | A theme is a starting point, not a live link |
| 8 | Fonts from a bundled list | Five self-hosted variable fonts, each loaded only when chosen, none in the first load | `docs/adr/0025` (the first load stays small) |
| 8 | (not in the plan) | A collapsed sidebar is an icon rail with flyouts, the sidebar can be on either side, and the top bar can be solid, tall or scrolling | The Stage 4 note ("the collapsed rail comes with the Sidebar menu") |
| 9 | The gateway serves the built Angular application in production (plan 1.1) | Built in Stage 9: `Spa:Root`, files cached by their content, the application's own addresses answered with the page, and a content security policy that allows scripts only from the application ([0035](adr/0035-the-gateway-serves-the-application.md)) | Until then only the development setup existed; the session cookie needs the application and the API on one origin |
| 9 | Critical styles inlined into the page (an Angular default) | Switched off in the production build | The tool that inlines them adds an inline script, which a strict policy forbids |
| 9 | A failed sign-in for an unknown account is logged | Only a fingerprint of the typed name is kept, never the name | People type their password in that box; a name that looks like a username can be one |
| 9 | Dependencies are pinned and locked | One high advisory in a transitive package (`Microsoft.Bcl.Cryptography` 10.0.2) fixed by pinning it to 10.0.16; the .NET runtime must be 10.0.16 or later | [`security-checklist.md`](security-checklist.md) |
| 9 | Demo data | `scripts/dev/seed-demo.mjs` makes it through the platform's own API (two companies, four roles, five people, a year with periods in mixed states, the organization's brand colour); `e2e/demo.e2e.ts` runs the demonstration script as a test | The demonstration is run on the real code path, and is checked, not described |
| 9 (follow-up) | A company is made empty; its years are made by hand (plan 4.2) | A company is made with the calendar year that holds today, Open, with its twelve monthly periods and the current month Open, in the same save; the seed gives it to companies that have no year ([0036](adr/0036-a-company-starts-with-its-current-financial-year.md)) | The header has a year and a period from the first day; the client asked for it |
