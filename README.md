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
| `docs/` | Architecture, configuration, local runbook and decision records (`docs/adr/`) |
| `scripts/` | Helpers to run and test everything locally |

## Current stage

**Stage 1 – Architecture and solution skeleton: done.** Everything compiles, all four backend processes and the UI start, the gateway
routes to the services, and 153 .NET tests plus the front-end checks pass. There is no database and no login yet; those are Stages 2 and 3.

## Quick start

Prerequisites, one-time setup and troubleshooting are in [`docs/runbook-local.md`](docs/runbook-local.md). In short:

```bash
scripts/dev/run-all.sh      # build, then start the gateway, three services and the Angular dev server
scripts/dev/stop-all.sh     # stop them
scripts/test-all.sh         # .NET tests, then Angular lint and tests
```

Open <http://localhost:4200>. It shows the status of the gateway and each service, read through the gateway.

## Ports

| Process | Public (HTTPS) | Internal (loopback HTTP) |
|---|---|---|
| Gateway | 7100 | none |
| Identity service | 7101 | 7201 |
| Administration service | 7102 | 7202 |
| Audit service | 7103 | 7203 |
| Angular dev server | 4200 (HTTP) | none |
