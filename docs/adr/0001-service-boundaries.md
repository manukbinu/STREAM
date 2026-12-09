# 0001. Four processes: gateway, Identity, Administration, Audit

Status: Accepted (2026-12-09)

## Context

The specification asks for microservices but warns against creating many without a reason. Authentication must keep working when anything else
is down, the activity log must not sit in the path of business transactions, and later business modules will need company and branch data.

## Decision

| Process | Owns |
|---|---|
| Gateway (YARP) | The only public entry: routing, TLS, rate limits, security headers |
| Identity | Users, credentials, sessions, roles, the permission catalog and evaluator, user-to-company/branch access, signing keys |
| Administration | Companies, branches, settings, appearance and personalization |
| Audit | The activity log and its own database |

- **Public URLs are grouped by module, not by service** (`/api/v1/administration/users` goes to Identity, `/api/v1/administration/companies` to Administration).
  The gateway decides; an endpoint can move between services without a client change.
- **Users and roles live in Identity**, not Administration. Splitting a user from their credentials and permissions would make "create user" a distributed transaction.
- **Identity never calls another service on a request path.** It keeps a local replica of company and branch ids (fed by Administration's events, rebuildable from an
  internal endpoint), so assignments have real foreign keys and login needs nobody else. An architecture test forbids HTTP clients in Identity's core.

## Consequences

The Administration menu in the UI is served by two services. The replica needs a reconciliation path. Four deployables is the minimum the specification names; a
fifth needs a written reason.
