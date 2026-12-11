# Company ERP: working agreement

Angular 22 + .NET 10 + PostgreSQL, microservices with Clean Architecture, built in stages (1 to 9, plus 3B and 5B). The approved plan is
`docs/implementation-plan.md`, amended by `docs/implementation-plan-financial-context.md`; read them, and `docs/architecture.md`, before changing anything structural.

## Rules that always apply

- **Stage gates.** Work on one stage at a time, verify it, report, and wait for the go-ahead. Do not start a later stage, or any business
  module beyond Administration and Settings, without explicit approval. Do not invent business rules; ask.
- **One git branch.** Commit and push on `main` only. Never create a branch per push, stage or feature. Commit only when asked.
- **Shared components only.** Every reusable UI element (Save, Cancel, Delete and every other action button, inputs, selects, tables, dialogs, cards,
  alerts, page layouts) is an `erp-*` component in `company-erp-ui/src/app/shared`, imported from `@erp/ui`. A feature never writes a native
  `<button>`, `<input>`, `<select>`, `<textarea>` or `<table>`, and never imports `@angular/cdk`, `@angular/aria` or an icon package. Lint enforces
  this. If a feature needs something the library lacks, add it to the library first.
- **Modal-first records.** Every Create opens the shared popup form (`ModalService`, `erp-form-modal`, from `@erp/ui`); Edit and View reuse it. No create or edit pages: a feature route ending in
  `new`, `create`, `add` or `edit`, and a native `<dialog>`, fail lint. A feature supplies its form component (opened with `ModalService.open`, from Stage 5 through `defineRecordModal`); the library owns sizing, focus, the unsaved-changes
  question and the footer. Size is `auto` unless a form needs otherwise; a very complex record uses `size: 'fullscreen'`, still not a page (`docs/adr/0015`).
- **One visual identity.** Glass layers (shell, modals, popovers, toasts) with neumorphic controls (buttons, inputs, cards), in light and dark, as tokens. Raised means press, inset means type, flat
  means read; one filled primary action per view; tables and form bodies are flat; never blur something that scrolls or repeats. Do not add another style or a per-feature look (`docs/adr/0014`).
- **Design tokens only.** No colour, font size, shadow, z-index, radius, blur or transition-time literal outside `src/app/theme`, not even in `src/app/shared`: components read `var(--erp-*)`. Change a brand or status colour by editing its seed and running `node tools/derive-tones.mjs --write` in `company-erp-ui`, never by hand.
- **Every database table** has the eight audit columns (`id`, `created_by`, `created_at`, `modified_by`, `modified_at`, `deleted_by`, `deleted_at`,
  `is_deleted`) and soft delete, from `AuditableEntity` and `ErpDbContext`; ids come from the schema's HiLo sequence. Time comes from an injected `TimeProvider`, never `DateTime.UtcNow`.
  Queries never use the parameterless `IgnoreQueryFilters()`. Services connect as their own least-privilege role and never migrate themselves (`scripts/db/migrate.sh`).
- **Branch and financial period** (from Stage 3B, `docs/adr/0016`). A table that belongs to a branch or a financial period derives from `BranchEntity`, `FinancialPeriodEntity` or
  `BranchFinancialPeriodEntity` (company-wide data from `CompanyEntity`). Never declare `BranchId` or `FinancialPeriodId` by hand, bind them from a request, or change them after insert. Global master
  data and configuration tables carry neither. Company, branch and period reach the backend only in the `X-Company-Id`, `X-Branch-Id` and `X-Financial-Period-Id` headers, validated on every
  request; a command that posts a transaction implements `IPostsToPeriod`.
- **Scoped tables, as built** (Stage 3B, `docs/adr/0022`). A service's DbContext names its branch and period tables (`BranchEntityType`, `FinancialPeriodEntityType`); a period-scoped entity states its date (`ITransactionDated`, or `IPostingChild` for a line);
  a status an entity changes itself raises a named activity (`Raise`) and is marked `[RecordedByActivity]`; a property that may change after its period closes is `[SettlementData]`. Branch data is read only with a selected branch or a stated `BranchAccess`.
- **The browser session** (Stage 4, `docs/adr/0023`). The access token lives in memory only; a feature never reads, stores or sends a credential, and never calls `fetch` or `XMLHttpRequest`: it uses `HttpClient`, whose interceptors add the bearer token, the correlation id and
  the working-context headers, renew the session, and turn every failure into an `ApiError` (stable `code`, field errors, correlation id). The menu comes from `GET /me/navigation` and is never written by hand; Logout is added by the shell and is always its last entry.
  A person's appearance is a preference on the server (`docs/adr/0024`); the theme engine paints it, nothing else does.
- **Where a person may work** (Stage 5, `docs/adr/0026`, `0027`). A person's companies and branches are part of the security snapshot (`OrgScope`), which every service reads through `ICallerSecurity`; the context middleware refuses a company or branch the person was not given (`context.*` codes), and an endpoint declares
  `[RequireOrgContext]`, `[RequireBranch]` or `[IgnoreOrgContext]` (personal data, such as `/me` and preferences, ignores it). Identity keeps its own copy of the companies and branches, fed by Administration's outbox, so no service reads another's tables. Only the first administrator may use every company (`create-user --all-companies`); the application cannot give it.
- **Financial years and periods** (Stage 5B, `docs/adr/0017`, `0031`). A year and a period are company data with the life cycle Draft, Open, Closed, Locked, which only the entity's own methods move (`Open`, `Close`, `Lock`, `Reopen`, each raising its named activity); reopening needs a reason and its own permission (`reopen`, `reopen-locked`). An endpoint that needs a period says `[RequireFinancialPeriod]`
  and a service that holds period data registers `AddErpWorkingPeriodCheck()`; a transaction posts only to an Open period (the posting guard), and a screen never decides that for itself.
  A company is made with the calendar year that holds today (Open, twelve monthly periods, the current month Open) in the same save, and the migrator's seed gives it to a company that has none (`docs/adr/0036`): never make a company's year by hand in a test or a script without looking for it first.
- **Serving and releasing** (Stage 9, `docs/adr/0035`, `docs/deployment.md`, `docs/security-checklist.md`). In production the gateway serves the built application (`Spa:Root`) under a content security policy that allows scripts only from itself: add no inline script, no `eval`, no outside host. Run the whole end-to-end suite twice before a release (the dev server, and `E2E_PRODUCTION=1 E2E_BASE_URL=https://localhost:7100` against the production build)
  with the three limits raised (`Auth__RateLimits__Login__PermitLimit=1000 Auth__RateLimits__Refresh__PermitLimit=100000 RateLimiting__Global__PermitLimit=100000`) on the platform, and re-run the two audits of the security checklist.
- **Personalization** (Stage 8, `docs/adr/0034`). The server's registry of settings is the authority (a fixed list of choices and colours, no raw CSS, no free text, no external address); the effective value of a setting is one pure function (`AppearanceResolver`) of the person's value, the organization's default and its lock, and text size and effects are never lockable. An uploaded picture is judged by its bytes and kept unchanged
  (PNG, JPEG, WebP; random name; outside any web root; `nosniff`); nothing is re-encoded. A change to what everybody sees raises one `ModifySettings` entry.
- **The look a new server starts with** (`docs/adr/0037`) is `Persistence/Seed/organization-look.json` in Administration.Infrastructure: write it with `scripts/db/export-look.sh`, never by hand; the seed adds it only where the organization has said nothing.
- **The activity log** (Stage 7, `docs/adr/0033`). It is read through one scope rule (`ActivityScopeRule`): a person sees only the entries of the companies and branches they have, and what they may not see is "not found". An entity that is itself a company or a branch implements `ICompanyRecord` or `IBranchRecord`, so its entries carry its own id; every entry names its record (`labels.record`). Nobody changes the log
  (insert-only role, a trigger that also refuses TRUNCATE); a secret never reaches it (`[SensitiveData]`, the scrubber, and `ActivitySecretsTests`, which scans every column of every row for the run's passwords, hashes, tokens and keys: extend it when a new kind of secret appears).
- **Operations** (`docs/adr/0041`). Lives in the Administration service under `/api/v1/operations`. Its records are branch entities that a company keeps shared or branch-wise, list by list: a handler reads through `BranchReach.VisibleAsync<T>()` and calls `PrepareWriteAsync<T>()` before a change. A customer's files go to the private files folder, never `media_assets` (which is public).
- **Records and lists** (Stage 5, `docs/adr/0028`). A screen that manages records is a list (`injectListQuery`, `erp-list-page`, `erp-data-table`, `erp-paginator`, `erp-filter-bar`, `erp-row-actions`), one form component and one `defineRecordModal`; the address carries `?view=` and `?edit=`, so Back and a shared link work. In Administration a list is
  built with `injectRecordList` and a form with `injectRecordModal`; the working context is one `WorkingContextStore` per browser tab, and a list that depends on it reloads when its `key()` changes.
- **No secrets in the repository.** Secrets come from user-secrets or environment variables. Angular receives none.
- **Backend authorization is the authority.** The UI hides what a user cannot do; the API still refuses it. Every endpoint declares its access rule: `[HasPermission(PermissionCodes...)]`, `[Authorize]`, `[AllowAnonymous]`, or `[InternalEndpoint]` on a controller routed under `internal/`;
  an endpoint that declares nothing is refused at run time and fails an architecture test. A module's permissions are one manifest in `Contracts/Authorization` plus its `PermissionCodes` constants (`docs/adr/0020`). Tokens carry no permissions (`docs/adr/0018`, `0021`).
- **Results, not exceptions,** for expected failures. One error contract for every service (RFC 9457 problem details with a stable `code`).

## Commands

```bash
scripts/db/setup-local.sh              # once: roles, databases, schemas, user-secrets (needs PostgreSQL: brew services start postgresql@17)
scripts/db/migrate.sh                  # apply migrations and seeds to mainDB, activitylog and the *_test databases
scripts/dev/run-all.sh                 # start everything (logs in .run/logs)
scripts/dev/stop-all.sh                # stop everything
scripts/test-all.sh                    # all tests and lint

cd CompanyERP && dotnet build CompanyERP.slnx
cd CompanyERP && dotnet test --solution CompanyERP.slnx     # xunit v3 on Microsoft.Testing.Platform
cd CompanyERP && dotnet test --project Tests/UnitTests/CompanyERP.Architecture.Tests/CompanyERP.Architecture.Tests.csproj

cd company-erp-ui && npm start         # dev server, proxies /api to the gateway
cd company-erp-ui && npm run lint      # eslint + stylelint + import boundaries
cd company-erp-ui && npm run test:tools   # proves the lint rules and audits the design tokens (WCAG AA in light and dark)
cd company-erp-ui && npm test -- --watch=false
cd company-erp-ui && npm run e2e         # Playwright against the running platform (docs/runbook-local.md): scripts/dev/run-all.sh first
```

## Conventions

- .NET: file-scoped namespaces, nullable on, warnings are errors. Package versions live only in `CompanyERP/Directory.Packages.props` and Microsoft
  packages stay on the 10.0.x line (.NET 11 is already on NuGet). Each service has Domain, Application, Infrastructure and API projects; the
  allowed references are enforced by `CompanyERP.Architecture.Tests`, so a new project must be added to its rules.
- Handlers: one `IHandler<TRequest, TResponse>` per command or query, registered with `AddHandlersFromAssembly`; controllers derive from
  `ErpControllerBase` and return `FromResult(...)`.
- Public URLs are `/api/v1/<module>/<resource>`, grouped by module, not by service. The gateway decides which service answers.
- Angular: standalone, zoneless, signals, Reactive Forms (the specification requires them), Vitest. File names follow the 2025 style guide
  (`button.ts`, not `button.component.ts`). Feature code never reaches into another feature.
- Ports: gateway 7100; services 7101 to 7103 public and 7201 to 7203 internal (loopback only); Angular 4200. macOS reserves 5000 and 7000.

## Where to look

`docs/architecture.md` (design), `docs/database.md` (data and the activity log), `docs/ui-library.md` (design system: tokens, theme engine, components), `docs/configuration.md` (settings and secrets), `docs/runbook-local.md` (run it), `docs/adr/` (why).
