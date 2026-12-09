# Running locally (no Docker)

## Prerequisites

| Tool | Version | Check |
|---|---|---|
| .NET SDK | 10.0.x (pinned in `CompanyERP/global.json`) | `dotnet --version` |
| Node.js and npm | Node 22 or newer | `node --version` |
| Angular CLI | 22.x | `ng version` |
| PostgreSQL | 17 (Homebrew) | `psql --version`. Needed from Stage 2; not used yet |

## One-time setup

```bash
dotnet dev-certs https --trust                 # trust the local HTTPS certificate (asks for your password)
cd CompanyERP && dotnet tool restore           # installs the pinned dotnet-ef (needed from Stage 2)
cd ../company-erp-ui && npm install
```

## Run

```bash
scripts/dev/run-all.sh      # builds, starts gateway + 3 services + Angular, waits until they are healthy
scripts/dev/stop-all.sh
```

| URL | What |
|---|---|
| <http://localhost:4200> | The Angular app (a status page for now) |
| <https://localhost:7100/api/v1/system/status> | Gateway's view of every service (Development and Testing only) |
| <https://localhost:7101/swagger> | Swagger UI of the Identity service. 7102: Administration, 7103: Audit |
| `http://localhost:7201/health/ready` | Identity's readiness on its internal port. 7202, 7203 likewise |

Logs: `.run/logs/<name>.log` (and `CompanyERP/**/logs/` rolling files). Process ids: `.run/pids/`.

To run one piece by hand: `cd CompanyERP/Services/IdentityService/Identity.API && dotnet run --launch-profile Development`.

## Test

```bash
scripts/test-all.sh
```

| Suite | Command |
|---|---|
| All .NET tests | `cd CompanyERP && dotnet test --solution CompanyERP.slnx` |
| Architecture rules only | `cd CompanyERP && dotnet test --project Tests/UnitTests/CompanyERP.Architecture.Tests/CompanyERP.Architecture.Tests.csproj` |
| Angular unit tests | `cd company-erp-ui && npm test -- --watch=false` |
| Angular lint (eslint, stylelint, import boundaries) | `cd company-erp-ui && npm run lint` |

The .NET integration tests host every service and the gateway in memory, so they need no running servers and no ports.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `address already in use` on 7100 to 7103, 7201 to 7203 or 4200 | A previous run is still up: `scripts/dev/stop-all.sh`, or find it with `lsof -iTCP:7100 -sTCP:LISTEN` |
| Port 5000 or 7000 refused | macOS AirPlay Receiver owns them. This project does not use them |
| Browser warns about the certificate | Run `dotnet dev-certs https --trust`, then restart the browser |
| Gateway status shows a service as `Unhealthy` | That service is not running or has not finished starting: check `.run/logs/<service>.log` |
| `NETSDK1045` or the wrong SDK | Install .NET 10.0.4xx; `global.json` pins the feature band |
| `dotnet test` says VSTest is not supported | Run it from the `CompanyERP` folder so `global.json` (Microsoft.Testing.Platform) is picked up |
