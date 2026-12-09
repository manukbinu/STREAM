# Database

How the data is stored, who may touch it, and how a change in a service ends up in the activity log. Decisions and their reasons are in
[`adr/0003`](adr/0003-database-topology.md), [`0004`](adr/0004-audit-columns-and-soft-delete.md), [`0005`](adr/0005-transactional-outbox.md),
[`0011`](adr/0011-ids-from-a-per-schema-hilo-sequence.md) and [`0012`](adr/0012-activity-events-are-raw-json-judged-one-by-one.md).

## Topology

| Database | Schema | Used by | Application role | Owner role (migrations only) |
|---|---|---|---|---|
| `mainDB` | `identity` | Identity | `erp_identity_app` | `erp_main_owner` |
| `mainDB` | `administration` | Administration | `erp_administration_app` | `erp_main_owner` |
| `activitylog` | `activity` | Audit | `erp_activity_app` | `erp_activity_owner` |

`mainDB` is created quoted, so the capital letter is real. The automated tests use `mainDB_test` and `activitylog_test`, never the development data.

None of the five roles is a superuser. Each application role can use only its own schema, and no foreign key or grant crosses a service boundary, so a schema can move
to its own database later by changing a connection string.

| Role | May | May not |
|---|---|---|
| `erp_identity_app`, `erp_administration_app` | Read and write the tables of its own schema; use that schema's sequences | Change the structure of anything; see the other service's schema; read `__ef_migrations_history` |
| `erp_activity_app` | `INSERT` and `SELECT` on `activity.activity_logs` | `UPDATE`, `DELETE`, `TRUNCATE`; read `__ef_migrations_history` |
| `erp_main_owner`, `erp_activity_owner` | Create and change tables (the migrator only) | `UPDATE` or `DELETE` activity rows: the append-only trigger refuses it for the owner too |

## Set up and migrate (local)

PostgreSQL 17 from Homebrew runs as a service. Local connections are trusted, so the passwords below are not checked locally, but the roles' grants still apply.

```bash
brew services start postgresql@17
scripts/db/setup-local.sh      # roles, databases, schemas, grants (also *_test); new random passwords and internal key into user-secrets
scripts/db/migrate.sh          # EF Core migrations and the idempotent seed, for mainDB, activitylog and the *_test databases
```

Both scripts are safe to repeat. `setup-local.sh` rotates the passwords and the internal API key, so restart the services after running it again. Nothing is ever dropped.
Services never migrate themselves: the `DbMigrator` tool does, with the owner credentials, so an application role never needs the right to change a schema.

## What exists after Stage 2

| Table | Holds |
|---|---|
| `identity.users` | Users. The system user (`id` 1, `system`, cannot sign in) is seeded; Stage 3 added the credential and lockout columns (below) |
| `identity.outbox_messages`, `administration.outbox_messages` | Events waiting to be delivered to the Audit service |
| `activity.activity_logs` | The activity log (written only by the Audit service) |
| `<schema>.__ef_migrations_history` | EF Core's own record of applied migrations |

## What Stage 3 added to the `identity` schema

| Table | Holds |
|---|---|
| `users` (extended) | Normalised username and email (unique, case-insensitive), password hash (never logged or audited), must-change flag, failed-login count, lockout end, last sign-in |
| `user_sessions` | One per sign-in: persistent or not, address and browser, last seen, expiry, when and why it ended |
| `refresh_tokens` | Only the SHA-256 of each token, its session, the token it replaced (`parent_id`), expiry, when spent |
| `roles`, `user_roles` | Roles (the protected `system-administrator`) and who holds them |
| `permission_nodes`, `permission_actions`, `permission_entries` | The catalog: the module, section, menu and page tree, the verbs, and which verbs exist on which page. Synchronised from the manifests by the migrator |
| `role_grants`, `user_permission_rules` | What a role grants at a node for one verb or all; what a person is directly granted or denied (the evaluator's inputs) |
| `authz_changes` | The change feed: which user or role changed, stamped by PostgreSQL with the id of the transaction that wrote it (`pg_current_xact_id()`). Purged after a day |

The housekeeping that keeps `authz_changes`, spent `refresh_tokens` and ended `user_sessions` from growing for ever runs hourly inside Identity (physical deletes of operational rows; the activity log is the durable record of who signed in and out). A migration backfills the normalised username of existing rows.

## The eight standard columns

Every table carries them, from one base class (`AuditableEntity`) and one EF convention (`ErpDbContext`), so a new table cannot leave one out.
`SchemaConventionTests` reads `information_schema` and fails if any table in any of the three schemas lacks one or has the wrong type.

| Column | Type | Filled |
|---|---|---|
| `id` | `bigint`, primary key | Before the insert, from the schema's `id_hilo` sequence (see below) |
| `created_by`, `created_at` | `bigint not null`, `timestamptz not null` | On insert: the acting user (or the system identity) and the time from `TimeProvider` |
| `modified_by`, `modified_at` | `bigint`, `timestamptz` | On every update |
| `deleted_by`, `deleted_at` | `bigint`, `timestamptz` | On soft delete |
| `is_deleted` | `boolean not null default false` | On soft delete |

- **Ids.** One `id_hilo` sequence per schema, starting at 1000 and stepping by 10; the application takes a block of ten and hands the ids out locally. Ids below 1000 are reserved for
  seeded rows, which is why the system user is `1`. `activity_logs` is the exception: its ids are an identity column, also from 1000.
- **Soft delete.** Deleting an entity sets the three delete columns instead. A named query filter (`SoftDelete`) hides such rows from every query. `IncludeDeleted()` and `OnlyDeleted()` lift only
  that filter; the parameterless `IgnoreQueryFilters()` is banned by an analyzer so nobody lifts company isolation by accident. Restoring goes through `AuditableEntity.Restore()`.
- **Concurrency.** PostgreSQL's own `xmin` is the row version, so there is no ninth column and a stale edit returns a conflict.
- **Names.** Physical names are snake_case (`created_by`); the C# properties keep the specification's names (`CreatedBy`).
- **Time.** Always UTC, always from an injected `TimeProvider`. `DateTime.UtcNow` and `DateTimeOffset.UtcNow` are banned by an analyzer.

## Company and branch scope

Business entities carry `company_id` and `branch_id`, and `Company` and `Branch` named query filters apply them to every read from the request's `OrgContext`.
Writes are guarded too: `SaveChanges` stamps the scope from the context and refuses any attempt to change it.

The context has three states, so a forgotten context fails loudly instead of returning nothing or everything: **unset** (reading it throws), **scoped** (a company, optionally a branch),
and **system**, which needs a reason from a short allow-list (`SystemScopeReasons`: the outbox dispatcher, the migrator, the activity recorder, audit ingestion and health checks).

## From a change to the activity log

```
handler ─► DbContext.SaveChanges ─┬─ entity rows            (audit columns stamped by the interceptor)
                                  └─ outbox_messages row    (the activity event, in the SAME transaction)
                                         │ background dispatcher: batches, backoff, pause while the receiver is down
                                         ▼
        Audit service  POST /internal/v1/activity-events    (internal port 7203, X-Internal-Api-Key)
                                         ▼
        activitylog.activity.activity_logs                  (INSERT ... ON CONFLICT DO NOTHING; append-only)
```

1. **Capture.** `ErpSaveChangesInterceptor` runs three steps in one `SaveChanges`: `OrgWriteGuard`, then `AuditStamper` (stamps the columns; turns a delete into a soft delete and detects a restore), then
   `ActivityCapturer`, which writes one `OutboxMessage` per create, update, delete or restore. Because ids come from the sequence before the insert, the event carries the real id and the whole thing is one
   atomic save. Events for things that are not a row change (login, permission changes, later) go through `IActivityRecorder`: `Stage` joins the current unit of work, `RecordAsync` uses its own transaction.
2. **Delivery.** The dispatcher claims a batch with an optimistic lease (`xmin`), so several instances of a service never send the same message twice at once, and posts it over HTTP. Delivery is at least once.
   - *Outage* (unreachable, timeout, a 5xx, or a 401/403 that means the key is wrong): the destination is paused with exponential backoff (2 s doubling to 60 s). **The events' attempt counters do not move**:
     an outage is not their fault, so nothing is ever lost or parked because the Audit service was down.
   - *Rejection* (the receiver judged that one event invalid): only that event counts an attempt, is retried after a growing wait, and is **parked** after five rejections. A parked event is kept, alerted on, and can be re-queued.
   - Delivered rows are physically deleted after 14 days (the stated exemption from the audit-column rule: the activity log is the durable record).
   - `OutboxHealthCheck` reports *Degraded* when events are parked or the oldest undelivered one is older than the lag threshold.
3. **Ingestion.** The Audit service reads a batch of raw JSON events and judges each one on its own: malformed ones are rejected with the JSON path of the problem, the rest are stored. `ActivityPayloadScrubber`
   removes the values of keys containing `password`, `token`, `secret`, `apikey`, `authorization`, `cookie`, `connectionstring`, `credential`, `privatekey` or `signingkey` (at any depth) and truncates strings longer than
   2000 characters, so a sender's mistake cannot put a secret in the log. A repeat of an event already stored (the same source and event id) is ignored.
4. **Immutability.** There is no update or delete endpoint, the application role has no `UPDATE`/`DELETE` privilege, and a trigger refuses both for everyone, the owner included.

`activity_logs` is indexed for the Activity Log screen (Stage 7): time, user, organization, record (history of one record), module/section, activity type and correlation id, plus a unique index on the event id for idempotency.
Monthly partitioning is deferred on purpose (plan, section 2.3).

## What proves it

| Claim | Test |
|---|---|
| Every table has the eight columns with the right types; ids start at 1000; there is no physical `xmin` column | `SchemaConventionTests` |
| Each role can do what it should and nothing else, including the append-only trigger | `PrivilegeTests` |
| Stamping, soft delete, restore | `AuditStampingTests` |
| Company and branch isolation on reads and writes; the three-state context | `OrgScopeTests` |
| The event is written with the change or not at all | `ActivityCaptureTests` |
| Outage versus rejection, parking, leases, purge | `OutboxDispatcherTests` |
| Stale edits conflict | `ConcurrencyTests` |
| Scrubbing, per-event validation, idempotent storage | `ActivityPayloadScrubberTests`, `IngestionTests` |
| A change in Identity or Administration reaches `activitylog`; redelivery stores nothing twice; an outage loses nothing; a wrong key is an outage, not a rejection; a malformed event is rejected alone | `ActivityPipelineTests` |
| Sign-in, failure, theft, password change and sign-out reach the log, and no password, token or hash is anywhere in it | `AuthenticationActivityTests` |
| The housekeeping deletes only what is old, in the right order, as the application role | `IdentityMaintenanceTests` |

These run against the real `mainDB_test` and `activitylog_test`, brought up to date automatically before the run. There is no mock of PostgreSQL anywhere: the schema, the privileges and the trigger are the point.

## Production

- PostgreSQL must authenticate with `scram-sha-256`; the local `trust` setting is for development only. The passwords generated by `setup-local.sh` are then real.
- Run the `DbMigrator` as part of a deployment, with `ConnectionStrings__MainOwner` and `ConnectionStrings__ActivityOwner` in its environment, then start the services (which hold only their application role).
- Moving `activitylog` to another server is a change to `ConnectionStrings:Audit` and the migrator's `ConnectionStrings:ActivityOwner`.
