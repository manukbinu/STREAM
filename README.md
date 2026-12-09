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

**Stage 2 – Database design and foundation: built, awaiting review.** PostgreSQL has the roles, the `mainDB` and `activitylog` databases and their schemas; every table carries the eight audit columns with soft delete;
company and branch scope is enforced by the data layer; a change in a service is written to an outbox in the same transaction and delivered to the Audit service, which stores it in the separate, append-only activity log.
On the front end there are now design tokens (light, dark, compact), a theme engine with a safe brand colour, and the first shared components, shown in a UI kit. There is no login yet; that is Stage 3.
The previous stage, 1 (architecture and skeleton), is in the first commit. 302 .NET tests, 229 Angular tests and 76 lint-and-token checks pass.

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
