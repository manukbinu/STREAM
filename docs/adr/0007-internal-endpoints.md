# 0007. Internal endpoints on loopback ports with API keys

Status: Accepted (2026-12-09). Built in Stage 1.

## Context

Services need endpoints no browser should ever reach (activity ingestion, security snapshots, health probes). Relying on the gateway merely not routing them is one
misconfiguration away from exposing them.

## Decision

- A service listens on two ports: **public** HTTPS (reached only through the gateway) and **internal** HTTP on loopback (`localhost`).
- `InternalApiGuardMiddleware` classifies a request by the port it arrived on, which a client cannot forge:
  `/health/**` and `/internal/**` exist only on the internal port, the internal port serves nothing else, and `/internal/**` also needs `X-Internal-Api-Key`.
- Up to two keys are accepted at once, so a key is rotated without downtime. Keys are at least 32 characters, come from user-secrets or environment variables, and are compared
  in constant time. With no keys configured every internal call is refused.
- The gateway has no route to either prefix.

## Consequences

Probing from outside cannot tell that an internal endpoint exists (404, not 401). Plain HTTP on loopback is acceptable on one host; a multi-host deployment must bind the internal
port to a private interface and use TLS.
