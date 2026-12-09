# 0011. Ids come from a per-schema HiLo sequence

Status: Accepted (2026-12-09). Built in Stage 2. Refines [0004](0004-audit-columns-and-soft-delete.md): the audit columns are unchanged; only how `id` is generated differs from "identity column".

## Context

The plan gave every table `id BIGINT` as an identity column and wrote the activity event into the outbox in the same transaction as the business change, reading database-generated ids after the insert.
With identity columns that needs either two saves (insert, read the id, then write the event) or a second transaction, and the event and the change are no longer atomic.

## Decision

- Every schema has one sequence, `id_hilo`, starting at 1000 and stepping by 10, and EF Core's HiLo generator takes a block of ten ids at a time and assigns them **before** the insert.
- An entity therefore has its real id while the interceptor builds its activity event, and the entity row and the outbox row go out in **one `SaveChanges`, one transaction**: either both exist or neither does, with no temporary ids.
- Ids are still `bigint` primary keys, unique within their schema. Ids below 1000 stay reserved for seeded rows (the system user is `1`).
- `activity.activity_logs` is the exception: it is written by raw SQL (`INSERT ... ON CONFLICT DO NOTHING`, for idempotency), not by entity inserts, so it keeps an identity column, also starting at 1000.

## Consequences

Gaps in the id sequence are normal (an unused block, a rolled-back save) and mean nothing; nothing may rely on ids being consecutive. The application roles need `USAGE` on their schema's sequences, which `scripts/db/bootstrap.sql` grants as default privileges (so a sequence a later migration creates is covered); the tests that save through each application role prove it works.
