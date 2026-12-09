# Company ERP

An enterprise operations ERP: **Angular 22** front end, **.NET 10** microservices, **PostgreSQL**. No Docker, no Kubernetes: every
service runs directly on the machine.

It is built in stages, and each stage is reviewed before the next one starts. The approved plan is in
[`docs/implementation-plan.md`](docs/implementation-plan.md).

## Where things are

| Path | What |
|---|---|
| `CompanyERP/` | The .NET solution: building blocks, three services, the gateway, tools and tests |
| `company-erp-ui/` | The Angular application |
| `docs/` | Architecture, [database](docs/database.md), [UI library](docs/ui-library.md), configuration, local runbook and decision records (`docs/adr/`) |
| `scripts/` | Helpers to run and test everything locally |

## Current stage

**Stage 5B – Financial management: built and committed** (after Stage 5, the Administration module). Under **Administration → Financial Management** there are two screens, **Financial Year** and **Financial Period**, built like the others (a list with search and filters kept in the address, and one shared form in a modal; a year's view has the tabs *Details* and *Periods*).
Adding a year makes its periods (monthly, quarterly or none, as chosen); a year or a period moves through **Draft, Open, Closed and Locked** with a question first, and reopening a closed or locked one asks for a reason that is kept in the activity log; what a status forbids (editing, switching off, deleting) is shown switched off with the reason. The server refuses two years or two
periods that overlap (the database refuses them too, when two people save at the same moment), a year that opens with a gap in its periods, and a year that closes while a period is open. The header's year and period selectors are real: a period shows Open, Closed or Locked in words and a drawing, a closed or locked period can be chosen to be read, and the period travels with every request and is checked by the service that holds periods
([`adr/0017`](docs/adr/0017-financial-years-and-periods.md), [`0031`](docs/adr/0031-financial-years-and-periods-as-built.md)). Behind it: five new permission actions (open, close, lock, reopen, reopen a locked one), `[RequireFinancialPeriod]` for endpoints that need a period, and a way for future services to keep a copy of years and periods. The shared library gained a date picker, a question that wants a reason, and the life-cycle buttons.

Checked with 2,597 .NET tests (2,041 before; the whole database-backed suite includes two-connection races for the overlap and close-versus-reopen rules), 2,855 Angular unit tests and 120 tool tests, and 65 end-to-end tests in a real Chrome against the running platform (adding a year with its twelve periods, opening, closing and reopening with a reason, the header showing the period, an overlap refused beside its dates, a gap refused with its reason, plus everything of Stage 5). A production build has no warnings.

Stages 1 to 5 are committed (Stage 5: the Administration screens and the working context, [`adr/0026`](docs/adr/0026-where-a-person-may-work.md) to [`0030`](docs/adr/0030-companies-branches-and-the-working-context-as-built.md); Stage 4: the sign-in page, the shell and the first Settings screens, [`0023`](docs/adr/0023-the-angular-session.md) to [`0025`](docs/adr/0025-keeping-the-first-load-small.md); Stage 3B: [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md); Stage 3: [`0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md)). Next: Stage 6 (the permission matrix).

## Quick start

Prerequisites, one-time setup and troubleshooting are in [`docs/runbook-local.md`](docs/runbook-local.md). In short:

```bash
brew services start postgresql@17   # once
scripts/db/setup-local.sh           # once: roles, databases, secrets
scripts/db/migrate.sh               # creates the tables (repeat after pulling new migrations)

scripts/dev/run-all.sh              # build, migrate, then start the gateway, three services and the Angular dev server
scripts/dev/stop-all.sh             # stop them
scripts/test-all.sh                 # .NET tests, then Angular lint, lint-rule tests and unit tests
```

Open <http://localhost:4200> and sign in as `admin` (the first-run password is in the migrator's user-secrets, see [`docs/runbook-local.md`](docs/runbook-local.md)); <http://localhost:4200/dev/ui-kit> is the UI kit and <http://localhost:4200/dev/system-status> the platform status (development builds only). `npm run e2e` in `company-erp-ui` runs the end-to-end tests against the running platform.

## Ports

| Process | Public (HTTPS) | Internal (loopback HTTP) |
|---|---|---|
| Gateway | 7100 | none |
| Identity service | 7101 | 7201 |
| Administration service | 7102 | 7202 |
| Audit service | 7103 | 7203 |
| Angular dev server | 4200 (HTTP) | none |
