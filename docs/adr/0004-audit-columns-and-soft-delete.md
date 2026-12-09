# 0004. Eight audit columns on every table; soft delete

Status: Accepted (2026-12-09). Built in Stage 2. How `id` is generated is refined by [0011](0011-ids-from-a-per-schema-hilo-sequence.md).

## Context

Every table must carry `Id`, `CreatedBy`, `CreatedAt`, `ModifiedBy`, `ModifiedAt`, `DeletedBy`, `DeletedAt`, `IsDeleted`, in the real schema and not just the models, with UTC timestamps,
soft delete, restore, and an unambiguous identity for system-created rows.

## Decision

- One `AuditableEntity` base class and one shared EF convention give every table `id BIGINT` identity (primary key), `created_by BIGINT NOT NULL`, `created_at TIMESTAMPTZ NOT NULL`,
  `modified_by`, `modified_at`, `deleted_by`, `deleted_at`, `is_deleted BOOLEAN NOT NULL DEFAULT false`.
- A `SaveChanges` interceptor fills them from `ICurrentUser` and `TimeProvider`, and turns a delete into a soft delete.
- A named query filter (`SoftDelete`, EF Core 10) hides deleted rows. Restore lifts that one filter for one query. The parameterless `IgnoreQueryFilters()` is banned by an analyzer so
  nobody lifts company isolation by accident.
- **System identity:** user id 1 (`system`, cannot sign in) is a real row; ids below 1000 are reserved for seeded data.
- Join tables are full entities. Unique indexes are partial (`WHERE is_deleted = false`). Optimistic concurrency uses PostgreSQL's `xmin`, so there is no ninth column.
- A test reads `information_schema` and fails if any table lacks a column or has the wrong type.

## Consequences

Exemptions need the client's sign-off: EF's own migration-history table, and the outbox whose delivered rows are physically purged (the durable record is the activity log).
