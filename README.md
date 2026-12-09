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

**Stage 5 – Administration module: built and committed.** The organization can now be run from the application. **Administration** has four screens (Company, Branch, User, Role). Each is a list with search, filters, sorting and paging kept in the address, and one shared form that opens as a modal over the list to add, view or change a record
(a link such as `?view=7` opens the record, Back closes it and asks first if something was typed). Switching a record off, deleting it and bringing it back ask first and say what was done. A **User** has a *Profile* tab and a *Roles and access* tab (roles, the companies and branches they may work in, where they start) and an administrator can give them a temporary password;
a **Branch** belongs to the company you are working in; the sections without screens yet (Report, Settings) are listed as "to be defined".

The **working context** is real now: the header offers the companies and branches you may use, remembers your last choice on the server (per company) and in each browser tab, asks once when it cannot decide, and starts a person in the company they were given. Every service refuses a company or branch the person was not given, whatever the browser sends
([`adr/0026`](docs/adr/0026-where-a-person-may-work.md), [`0027`](docs/adr/0027-identitys-copy-of-companies-and-branches.md), [`0030`](docs/adr/0030-companies-branches-and-the-working-context-as-built.md)). Behind the screens: safeguards that stop anyone locking out the platform or handing out more than they hold ([`0029`](docs/adr/0029-people-roles-and-access-as-built.md)),
records that open from the address ([`0028`](docs/adr/0028-records-open-in-the-modal-from-the-address.md)), and Identity's own copy of the companies and branches, kept current through the outbox. The shared library gained the data table, paginator, filter bar, row actions, list page, description list, multi-select, lookup, tabs and drawer (see [`docs/ui-library.md`](docs/ui-library.md)).

Checked with 2,041 .NET tests (876 before), 2,335 Angular unit tests and 120 tool tests (lint rules, design-token contrast, icons), 62 end-to-end tests in a real Chrome against the running platform (the Administration screens end to end, the working context across tabs, a person given a company signing in to find it, forged company and branch headers refused, desktop to phone, axe with colour contrast), and one test that calls every endpoint that works inside a company with a company or branch the person was not given. A production build has no warnings.

Stages 1 to 4 are committed (Stage 3: sign-in, rotating refresh tokens, the permission catalog and evaluator, [`adr/0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md); Stage 3B: company, branch and financial period on every request and every scoped table, [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md); Stage 4: the sign-in page, the shell and the first Settings screens, [`0023`](docs/adr/0023-the-angular-session.md) to [`0025`](docs/adr/0025-keeping-the-first-load-small.md)). Next: Stage 5B (financial years and periods).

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
