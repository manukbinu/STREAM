# 0021. Propagating permission changes: snapshot, change feed, fail-closed

Status: Accepted (2026-12-09). Built in Stage 3. Refines [0006](0006-authorization-model.md).

## Decision

**The snapshot.** For each user Identity computes a *security snapshot*: id, name, whether the account is active, whether a password change is pending, a version, the sorted list of permission codes the user holds, and the ids of recently ended sessions. Other services fetch it from Identity's internal port and
check `[HasPermission]` against it (a binary search). The version is the newest change-feed entry that concerns the user; every response carries it as `X-Authz-Version`, and the browser fetches its permissions and menu again when the number moves.

**The change feed is written by observing, not by remembering.** `IdentityDbContext` watches every save: a user's state, a role's state, an assigned role, a grant, a direct rule, an ended session, any catalog row. Each affected user or role gets an `authz_changes` row in the same transaction. A new handler cannot forget to say a permission
changed, because the change itself is what is seen. An architecture test requires every entity of the model to be watched or ignored with a stated reason.

**The cursor cannot skip.** "Everything above the highest id I saw" is wrong when two transactions commit in the opposite order to the one they started in. Each row carries the id of its transaction (a database default), and the cursor is PostgreSQL's own answer to "which transactions have all finished" (`pg_snapshot_xmin`).
A reader takes the rows in the range from its cursor to that point: nothing is skipped, nothing is read twice.

**Each service instance polls** every two seconds with its own cursor (so several instances need no registry) and evicts exactly the users named, a role's holders when a role changed, or everyone when the catalog changed or more than 2,000 entries accumulated.

**The cache is careful.** A snapshot is kept at most five minutes (a safety net, not the mechanism). Concurrent requests for a user share one fetch; a request that arrives after that user's change was announced never joins a fetch that began before it; and an answer fetched while a change was announced is used by those already waiting but not kept.

**Fail closed.** A service believes nothing until it has heard the feed once. If the feed is silent for more than `Identity:FailClosedAfter` (3 minutes) it answers `503 auth.authorization_unavailable`, and when the feed returns it throws away everything it held, because changes may have been missed. Until then a short outage changes nothing. The `security` readiness check is
unhealthy while the feed is not being followed.

**Enforcement is deny by default.** An endpoint that declares no access rule is refused (a fallback policy), and an architecture test fails the build. `[HasPermission(code)]` builds its policy on demand. `[Authorize]` means signed in *and* not blocked by a pending password change. `[AllowAnonymous]` is for the few public endpoints. `[InternalEndpoint]` marks the service-to-service surface that the
internal port and API key already guard; a test requires it on exactly the controllers routed under `internal/`. The refusals: `auth.unauthenticated` (401), `auth.permission_denied` and `auth.password_change_required` (403), `auth.authorization_unavailable` (503).

## Consequences

A change made in Identity is enforced in every other service in about two seconds, which the integration tests prove with a service of their own in between (grant, deny, role switched off, account switched off, sign-out, password gate). The price is one internal request per active user per five minutes per instance, plus a poll every two seconds.
