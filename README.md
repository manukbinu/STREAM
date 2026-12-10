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

**Stage 8 – Personalization: built and committed** (after Stage 7, the activity log). **Settings** now has seven screens. Every person has **Typography** (a font from a bundled list, each shown in its own face and loaded only when chosen; text size and weight), **Theme** (light, dark or the device's, the five colours, depth and effects, with named custom themes to save and apply), **Navbar** (glass or solid, height, fixed or scrolling), **Sidebar**
(expanded, an icon rail with flyouts, or hidden until opened; either side) and **Layout** (content width, corners, cards, buttons, tables, icons, fields); each previews live, saves to the account so it follows the person to any device, and has a Reset that always works. Administrators have **Login Page** (headline, message, colours, a logo and a background picture, with a live preview of the sign-in card) and **Organization Defaults**
(a default for every setting and a lock that switches it off for everybody, shown to them as "Set by your organization"; text size and effects can never be locked, because they are how some people can read the screen; organization themes everybody may apply). The sign-in page shows what the administrator wrote.

A colour set that cannot be read (below WCAG AA) is never painted: the page says why, with the ratio, and Save is blocked ([`adr/0034`](docs/adr/0034-personalization-as-built.md)). A picture is judged by its bytes (PNG, JPEG, WebP only; a text file called `logo.png` is refused), kept unchanged under a random name outside any web root and served with `nosniff`. Every change to what everybody sees is one entry of the activity log.
The shared library gained a colour picker, a slider and an image upload.

Checked with 3,681 .NET tests, 4,368 Angular unit tests and 165 tool tests (lint rules, design-token contrast for every colour role in both themes, icons), and 68 end-to-end tests in a real Chrome against the production build served by the gateway (an organization lock reaching another person, the sign-in page showing the administrator's words, a picture refused by its content, the contrast guard and Reset, plus everything of Stages 5 to 7).
A production build has no warnings (first load 472 kB, 111 kB transferred).

Stages 1 to 8 are committed (Stage 7: the activity log, [`adr/0033`](docs/adr/0033-activity-log-queries-and-delivery-as-built.md); Stage 6: permission management, [`0032`](docs/adr/0032-permission-management-as-built.md); Stage 5B: financial management, [`0031`](docs/adr/0031-financial-years-and-periods-as-built.md); Stage 5: the Administration screens and the working context, [`0026`](docs/adr/0026-where-a-person-may-work.md) to [`0030`](docs/adr/0030-companies-branches-and-the-working-context-as-built.md);
Stage 4: [`0023`](docs/adr/0023-the-angular-session.md) to [`0025`](docs/adr/0025-keeping-the-first-load-small.md); Stage 3B: [`0016`](docs/adr/0016-working-context.md), [`0022`](docs/adr/0022-the-working-context-foundation-as-built.md); Stage 3: [`0018`](docs/adr/0018-access-tokens-and-signing-keys.md) to [`0021`](docs/adr/0021-propagating-permission-changes.md)). Next: Stage 9 (hardening and the demonstration).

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
