# 0003. Two databases, schema per service, least-privilege roles

Status: Accepted (2026-12-09). Built in Stage 2.

## Context

The specification requires a main database and a completely separate activity-log database on the same PostgreSQL server, movable to another server later, with restricted
credentials and separate migrations.

## Decision

| Database | Schema | Used by | Application role | Owner role (migrations only) |
|---|---|---|---|---|
| `mainDB` | `identity` | Identity | `erp_identity_app`: DML on `identity` only | `erp_main_owner` |
| `mainDB` | `administration` | Administration | `erp_administration_app`: DML on `administration` only | `erp_main_owner` |
| `activitylog` | `activity` | Audit | `erp_activity_app`: INSERT and SELECT only | `erp_activity_owner` |

- The names are exactly `mainDB` (created quoted, so case-sensitive) and `activitylog`. Tests use `mainDB_test` and `activitylog_test`.
- One DbContext, one migration set and one history table per service. No foreign key and no grant crosses a service boundary, so any schema can become its own database.
- Services never migrate themselves outside Development. A separate `DbMigrator` applies migrations and idempotent seeds with the owner credential.
- Physical names are snake_case; C# property names keep the specification's names.

## Consequences

Moving `activitylog` to another server is a connection-string change. Cross-service data (for example company ids in Identity) is replicated through events, never joined. Local
PostgreSQL currently trusts localhost connections, so least privilege is enforced by the roles' grants; a production server must use password authentication.
