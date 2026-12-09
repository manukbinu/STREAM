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

**Stage 3 – Authentication, JWT and the authorization engine: built, awaiting review.** The backend can now sign people in (username or email), keep them signed in with a rotating refresh token that detects theft, change their password and sign them out. Every service checks the same
signed access tokens against Identity's published keys. The permission catalog, the evaluator and the per-user security snapshot are in; a change made in Identity reaches the other services in about two seconds, a service that hears nothing from Identity for three minutes refuses requests rather than guess,
and an endpoint that declares no access rule is refused. Sign-in, sign-out, failures, password changes and stolen tokens are written to the activity log, with no secret in it. There is no login page yet (that is Stage 4); the first administrator signs in through the API, see [`docs/runbook-local.md`](docs/runbook-local.md).
The decisions are [`docs/adr/0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md). Stages 1 and 2 are in the first two commits. 475 .NET tests pass (a release build has no warnings); the Angular app was not changed by this stage.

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
