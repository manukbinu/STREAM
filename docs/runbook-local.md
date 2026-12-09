# Running locally (no Docker)

## Prerequisites

| Tool | Version | Check |
|---|---|---|
| .NET SDK | 10.0.x (pinned in `CompanyERP/global.json`) | `dotnet --version` |
| Node.js and npm | Node 22 or newer | `node --version` |
| Angular CLI | 22.x | `ng version` |
| PostgreSQL | 17 (Homebrew), running as a service | `pg_isready` |

## One-time setup

```bash
dotnet dev-certs https --trust                 # trust the local HTTPS certificate (asks for your password)
cd CompanyERP && dotnet tool restore           # installs the pinned dotnet-ef
cd ../company-erp-ui && npm install

brew services start postgresql@17              # PostgreSQL runs in the background from now on (stop: brew services stop postgresql@17)
scripts/db/setup-local.sh                      # roles, databases mainDB and activitylog (and *_test), schemas, grants; secrets into user-secrets
scripts/db/migrate.sh                          # creates the tables and seeds the system user
```

The two database scripts are safe to repeat; details and what they create are in [`database.md`](database.md). `setup-local.sh` issues new passwords and a new internal API key each time,
so restart the services after running it again.

## Run

```bash
scripts/dev/run-all.sh      # checks PostgreSQL, builds, migrates, starts gateway + 3 services + Angular, waits until they are healthy
scripts/dev/stop-all.sh
```

| URL | What |
|---|---|
| <http://localhost:4200> | The Angular app (a status page for now) |
| <http://localhost:4200/dev/ui-kit> | The UI kit: every shared component, with theme, density and brand colour controls. Development builds only |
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
| The lint rules and the design-token audit themselves | `cd company-erp-ui && npm run test:tools` |
| Production build | `cd company-erp-ui && npm run build` |

The .NET integration tests host every service and the gateway in memory, so they need no running servers and no ports. They do need PostgreSQL running and `scripts/db/setup-local.sh` run once, because they use the real
`mainDB_test` and `activitylog_test`; the test run brings those databases up to date by itself and tells you what to do if they do not exist.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `address already in use` on 7100 to 7103, 7201 to 7203 or 4200 | A previous run is still up: `scripts/dev/stop-all.sh`, or find it with `lsof -iTCP:7100 -sTCP:LISTEN` |
| Port 5000 or 7000 refused | macOS AirPlay Receiver owns them. This project does not use them |
| Browser warns about the certificate | Run `dotnet dev-certs https --trust`, then restart the browser |
| Gateway status shows a service as `Unhealthy` | That service is not running or has not finished starting: check `.run/logs/<service>.log` |
| `NETSDK1045` or the wrong SDK | Install .NET 10.0.4xx; `global.json` pins the feature band |
| `dotnet test` says VSTest is not supported | Run it from the `CompanyERP` folder so `global.json` (Microsoft.Testing.Platform) is picked up |
| `PostgreSQL is not accepting connections` | `brew services start postgresql@17`, then check with `pg_isready` |
| A service is `Unhealthy` with a database error, or a test says a database or role does not exist | `scripts/db/setup-local.sh` has not been run, or `scripts/db/migrate.sh` has not (or the secrets were rotated and the service not restarted) |
| `ConnectionStrings:Identity is not configured` | The user-secrets are missing: run `scripts/db/setup-local.sh` |
| The UI kit shows nothing at `/dev/ui-kit` or redirects to the status page | It is development-only: use `npm start`, not a production build |
