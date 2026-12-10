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

**All nine stages are built and committed.** The last one, **Stage 9 – Hardening and the demonstration**, closes the plan: the gateway now serves the built application itself in production (one origin for the page and the API, files cached by their content, a content security policy that allows scripts only from the application, [`adr/0035`](docs/adr/0035-the-gateway-serves-the-application.md)); a failed sign-in for an unknown account logs only a fingerprint of the name, because people type their password in that box;
one high advisory in a transitive package is fixed and the dependency audits are clean; and the platform can be shown. [`docs/security-checklist.md`](docs/security-checklist.md) lists every control, the test or command that proves it, the findings and what to do before the first real user; [`docs/deployment.md`](docs/deployment.md) says what to set on a server;
[`docs/demo-script.md`](docs/demo-script.md) is a 40-minute walk through the platform for the client, and `scripts/dev/seed-demo.mjs` makes its data through the platform's own API (two companies and their branches, four roles with permissions, five people, a financial year with periods locked, closed and open beside a draft next year, the organization's colour and sign-in words);
`e2e/demo.e2e.ts` runs the script's checks as a test.

**What the platform is, in a paragraph.** Sign in on a branded page; a menu the server builds from what you may do; a header where you choose the company, branch, financial year and period you work in, checked by the server on every request. Administration has companies, branches, people, roles with a permission matrix (what you may give is what you hold), financial years and periods with a Draft, Open, Closed and Locked life cycle (reopening needs a reason and its own permission; a company is made with this year's financial year and its current period open, [`adr/0036`](docs/adr/0036-a-company-starts-with-its-current-financial-year.md)),
and an activity log of everything anybody did, readable only for the companies and branches you have. Settings lets every person make the application theirs (fonts, colours that are never allowed to become unreadable, layout) and an administrator set the organization's look, lock what must stay the same, and brand the sign-in page. Nothing is a page you cannot leave: every record opens in a modal from a link that can be shared.
Behind it are three services, a gateway and two PostgreSQL databases, with the permission engine, the activity pipeline and the design system as shared building blocks, ready for the first business module.

**Checked with** 3,728 .NET tests (unit, architecture, persistence, and integration against real databases with real HTTP, including two-connection races and a scan of every stored activity entry for secrets), 4,412 Angular unit tests, 165 tool tests (lint rules, design-token contrast in both themes, icons), lint, a production build without warnings (first load 472 kB, 111 kB transferred),
and 96 end-to-end tests in a real Chrome against the running platform, run twice before a release: against the development server (94 run, 2 need the production build) and against the production build served by the gateway (86 run, with the content security policy enforced by its own test; 10 are development-only). Every end-to-end test also runs axe with colour contrast where it looks at a page.
Documents: [`docs/architecture.md`](docs/architecture.md), [`docs/ui-library.md`](docs/ui-library.md), the decisions in [`docs/adr/`](docs/adr/) (35), and the plan with the changes made while building it ([`docs/implementation-plan.md`](docs/implementation-plan.md), its appendix).

**Still the client's to decide** (plan, section 13): which operating system and where TLS ends, whether a role may differ per company, how long to keep the activity log, whether a second language and right-to-left are needed, what Report and Settings hold inside Administration, and an email provider for self-service password reset. Nothing beyond Administration and Settings is built: the next step is the first business module, on the platform that is here.

## Quick start

Prerequisites, one-time setup and troubleshooting are in [`docs/runbook-local.md`](docs/runbook-local.md). In short:

```bash
brew services start postgresql@17   # once
scripts/db/setup-local.sh           # once: roles, databases, secrets
scripts/db/migrate.sh               # creates the tables (repeat after pulling new migrations)

scripts/dev/run-all.sh              # build, migrate, then start the gateway, three services and the Angular dev server
scripts/dev/stop-all.sh             # stop them
scripts/test-all.sh                 # .NET tests, then Angular lint, lint-rule tests and unit tests
ERP_DEMO_PASSWORD='a password of at least 12 characters' node scripts/dev/seed-demo.mjs   # the demonstration data (docs/demo-script.md)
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
