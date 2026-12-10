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

**Stage 7 – The activity log: built and committed** (after Stage 6, permission management). **Administration → Activity → Activity Log** shows what people and the platform did: who, what, to which record, in which company, branch and period, newest first, with search and filters (kind of activity, module, section, kind of record, person, company, branch, period, a date range) kept in the address, and **Older / Newer** buttons instead of page numbers, so a log that is written to all the time cannot skip or repeat an entry.
An entry opens over the list with what changed (old and new values side by side, a context change as "from … to …", a reopening with its reason, technical details folded away) and a button for the **history of the record** it is about; a person's own activity is a tab of their record, and a financial year or period has its history one button away. A banner says when a service is behind in delivering its events.
The server shows a person only the entries of the companies and branches they have (an entry outside their access is "not found", never "forbidden"), the log cannot be changed by anybody (a trigger refuses update, delete and truncate even to the owner), and a test makes every kind of change the platform has and scans every stored row for the passwords, hashes, tokens and keys of the run: none is there ([`adr/0033`](docs/adr/0033-activity-log-queries-and-delivery-as-built.md)). Stop the Audit service, make changes, start it again, and every event arrives once; events a service had to park can be put back with `scripts/ops/requeue-outbox.sh`.
The shared library gained a date range picker, a diff viewer and a timeline. Small fixes on the way: a list no longer tells a person who may not add records to add the first one.

Checked with 3,130 .NET tests (2,884 before), 3,659 Angular unit tests and 120 tool tests, and 72 end-to-end tests in a real Chrome against the running platform (what an administrator did appearing in the log with who did it, an entry opening with before and after, the record's history, a person's activity tab, a person without the permission not being offered the log, axe with colour contrast, plus everything of Stages 5 to 6), and by stopping and restarting the real Audit service. A production build has no warnings.

Stages 1 to 7 are committed (Stage 6: permission management, [`adr/0032`](docs/adr/0032-permission-management-as-built.md); Stage 5B: financial management, [`0031`](docs/adr/0031-financial-years-and-periods-as-built.md); Stage 5: the Administration screens and the working context, [`0026`](docs/adr/0026-where-a-person-may-work.md) to [`0030`](docs/adr/0030-companies-branches-and-the-working-context-as-built.md); Stage 4: the sign-in page and the shell, [`0023`](docs/adr/0023-the-angular-session.md) to [`0025`](docs/adr/0025-keeping-the-first-load-small.md); Stage 3B: [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md); Stage 3: [`0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md)). Next: Stage 8 (personalization settings).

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
