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

**Stage 6 – Permission management: built and committed** (after Stage 5B, financial management). What people may do is now chosen in the application. A **role's permissions** open in a full-screen **matrix**: every menu and page of the catalog down the side, every action across the top, and a grant on a row covers everything under it, pages added later included (a box something above already covers is shown ticked and cannot be unticked below). The **System Administrator** role can be looked at and not changed; a role that grants more than you hold can be looked at too. A role has a **People** tab (who holds it, add and remove with a question), and a person has a **Permissions** tab with rules given directly (allow, or take away with a reason that is kept) and an **Effective permissions** view that says, for every page and action, whether it is allowed and why: it is the answer the server enforces, not a copy of the rules.
The server refuses what the screens hide: nobody can give what they do not hold (`reopen-locked` included), change a role that already grants more than they hold, lift a denial placed on themselves, lock themselves out of managing access, or leave the platform without somebody able to administer ([`adr/0032`](docs/adr/0032-permission-management-as-built.md)). A change takes effect in a session that is already open, without signing in again, as soon as that session next hears from the server (every response says which version of a person's permissions it was answered under).

Checked with 2,884 .NET tests (2,597 before), 3,101 Angular unit tests and 120 tool tests, and 69 end-to-end tests in a real Chrome against the running platform (a role given permissions in the matrix, a person who holds it seeing exactly that, a later change reaching their open session, a rule taking a page away with its reason and showing as such in what they may do, a person who adds a company being given it, axe with colour contrast on the matrix and the rules, plus everything of Stages 5 and 5B). A production build has no warnings.

Stages 1 to 6 are committed (Stage 5B: financial management, [`adr/0031`](docs/adr/0031-financial-years-and-periods-as-built.md); Stage 5: the Administration screens and the working context, [`adr/0026`](docs/adr/0026-where-a-person-may-work.md) to [`0030`](docs/adr/0030-companies-branches-and-the-working-context-as-built.md); Stage 4: the sign-in page and the shell, [`0023`](docs/adr/0023-the-angular-session.md) to [`0025`](docs/adr/0025-keeping-the-first-load-small.md); Stage 3B: [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md); Stage 3: [`0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md)). Next: Stage 7 (the activity log screens).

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
