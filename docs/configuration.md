# Configuration

## Environments

Every process reads `appsettings.json`, then `appsettings.{Environment}.json`, then user-secrets (Development only), then environment variables.
Later sources win. The environment comes from `ASPNETCORE_ENVIRONMENT`.

| Environment | Used for | Notes |
|---|---|---|
| `Development` | Your machine | Debug logging, rolling log files, Swagger UI, the developer HTTPS certificate, the gateway accepts the services' developer certificate |
| `Testing` | Automated tests and a shared test server | Warning-level logging, Swagger UI on, uses the `*_test` databases from Stage 2 |
| `Production` | The real server | No Swagger, no diagnostic endpoints, JSON logs, HSTS, a real certificate is required |

**Never put a secret in a committed file.** Locally, use `dotnet user-secrets` (Stage 2 adds `scripts/dev/setup-secrets.sh`); on a server, use environment
variables with `__` for nesting, for example `Internal__ApiKeys__0`. Angular receives no secrets and no connection strings.

## Settings

These apply to every backend service unless a column says otherwise.

| Key | Default | Meaning |
|---|---|---|
| `Kestrel:Endpoints:Public:Url` | `https://localhost:710x` (gateway `:7100`) | Where the process listens for HTTPS traffic from the gateway (or from browsers, for the gateway) |
| `Kestrel:Endpoints:Internal:Url` | `http://localhost:720x` (services only) | Loopback port for `/health/**` and `/internal/**` |
| `Kestrel:Endpoints:Public:Certificate` | none | Required in Production (`Path` and `Password`, or `Subject` and `Store`); Development uses the developer certificate |
| `Internal:Port` | `720x` (services) | Must equal the internal endpoint's port. The host refuses to start without it |
| `Internal:ApiKeys` | none | Up to two keys, 32 characters or longer. With none, every internal call is refused |
| `ForwardedHeaders:KnownProxies` | empty | Extra proxy IP addresses whose `X-Forwarded-*` headers are trusted. Loopback is always trusted |
| `SecurityHeaders:ContentSecurityPolicy` | `default-src 'none'; frame-ancestors 'none'` | Policy sent with every response |
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` (gateway `*`) | Accepted `Host` headers. Restrict the gateway's in Production |
| `Serilog:MinimumLevel` | `Information` | Standard Serilog configuration |
| `FileLogging:Enabled` / `Path` | `false` / `logs` | Rolling JSON file per service, 14 days kept. On in Development |

Gateway only:

| Key | Default | Meaning |
|---|---|---|
| `RateLimiting:Global:PermitLimit` / `WindowSeconds` | `600` / `60` | Requests per client IP per window. `/health/**` is exempt |
| `Downstream:Services:{name}:HealthUrl` | `http://localhost:720x/health/ready` | Readiness probes behind `/health/ready` and `/api/v1/system/status` |
| `ReverseProxy:Routes` / `Clusters` | see `appsettings.json` | YARP routing table and the address of each service |
| `ReverseProxy:Clusters:{name}:HttpClient:DangerousAcceptAnyServerCertificate` | `true` in Development only | Lets the gateway call a service that uses the developer certificate. Never set elsewhere |

Startup validation: a missing or malformed value (`Internal:Port`, a key that is too short, a bad proxy address, a rate-limit of zero) stops the process
with a message naming the setting, rather than failing on the first request.

## HTTPS in development

The ASP.NET Core developer certificate secures the gateway and the services. macOS asks for your password once:

```bash
dotnet dev-certs https --trust
```

The Angular dev server serves HTTP and proxies `/api` to the gateway, so the browser never talks to a service directly.

## Production notes

- Give each HTTPS endpoint a real certificate (`Kestrel:Endpoints:Public:Certificate`).
- Set `AllowedHosts` on the gateway to the real host name; add the proxy's address to `ForwardedHeaders:KnownProxies` if one sits in front of it.
- Keep every `Internal:*` and database secret out of files: environment variables or the operating system's secret store.
- The services' public ports should accept connections from the gateway only (firewall or bind address).
- Which operating system, process supervisor and TLS termination point the client will use is an open question (plan, section 13).
