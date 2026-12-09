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

**Stage 3B – Working-context foundation: built, awaiting review.** Backend only. A table now takes the base entity that matches what it is (company, branch, financial period, or both), and the platform adds its columns, composite keys, indexes, stamping and write guards, so a row's company,
branch and period cannot disagree, even through raw SQL. A user with no branch selected sees only their own branches. A row of a financial period is written only while the period is open and only on a date inside it; closing a period waits for writes already under way, and nothing
is written after it. A status an entity changes itself writes exactly one named entry to the activity log, which now carries the financial period it is about. There are no screens yet: the checks are proved on a sample transactional table, on real PostgreSQL. The decisions are
[`docs/adr/0016`](docs/adr/0016-working-context.md) and [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md).

Stage 3 (authentication, JWT and the authorization engine) is committed: sign-in, rotating refresh tokens, the permission catalog and evaluator, a change feed that reaches every service in about two seconds, deny by default ([`docs/adr/0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to
[`0021`](docs/adr/0021-propagating-permission-changes.md)). There is no login page yet (that is Stage 4); the first administrator signs in through the API, see [`docs/runbook-local.md`](docs/runbook-local.md). Stages 1 and 2 are in the first two commits. 565 .NET tests pass (a release build has no
warnings); the Angular app was not changed by either stage.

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

Open <http://localhost:4200> for the platform status, and <http://localhost:4200/dev/ui-kit> for the UI kit (development builds only).

## Ports

| Process | Public (HTTPS) | Internal (loopback HTTP) |
|---|---|---|
| Gateway | 7100 | none |
| Identity service | 7101 | 7201 |
| Administration service | 7102 | 7202 |
| Audit service | 7103 | 7203 |
| Angular dev server | 4200 (HTTP) | none |
