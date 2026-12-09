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

**Stage 4 – Login page and UI foundation: built, awaiting review.** You can now sign in. The application opens on a branded sign-in page (light and dark, phone to desktop), and a first administrator who has to change their password is taken to do it before anything else. Signed in, you get the shell: a glass sidebar whose menu the server builds from what you may open
(modules, then Settings, with **Logout always last**; a drawer on tablet and phone), a top bar with where you are, the working-context bar, a theme switch and the account menu. Settings has its first two screens: **Theme** (light, dark or match the device, a brand colour, how many visual effects) and **Typography** (text size). Both preview live, ask before throwing a preview away, and are saved to your account, so they follow you to any
device. Menu entries whose screens come in later stages open a placeholder, and the working-context bar (company, branch, financial year and period) is built with every state while its store waits for the companies of Stage 5.

Behind it: the session lives in memory only and is renewed when you use the application, one renewal at a time across tabs, and tabs sign in and out together ([`adr/0023`](docs/adr/0023-the-angular-session.md)); new endpoints for the menu, a person's preferences and the public branding ([`0024`](docs/adr/0024-the-menu-preferences-and-appearance.md)); a development-only `create-user` command for people to sign in as; icons as data and a small start-up path, so the first load is 93 kB compressed ([`0025`](docs/adr/0025-keeping-the-first-load-small.md)).
The shared library gained its form controls and the form modal, the select, menu, tooltip and toasts, and the page, avatar, badge, breadcrumb and navigation components (see [`docs/ui-library.md`](docs/ui-library.md)).

Checked with 876 .NET tests (565 before), 1,513 Angular unit tests and 120 tool tests (lint rules, design-token contrast, icons), 44 end-to-end tests in a real Chrome against the running platform (sign in and out, the forced password change, several tabs, the appearance following the account to a second browser, desktop to phone, keyboard use of the context bar), and axe with colour contrast in the real page.
A production build has no warnings.

Stages 1 to 3B are committed (Stage 3: sign-in, rotating refresh tokens, the permission catalog and evaluator, a change feed that reaches every service in about two seconds, [`adr/0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md); Stage 3B: company, branch and financial period on every request and every scoped table, [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md)).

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
