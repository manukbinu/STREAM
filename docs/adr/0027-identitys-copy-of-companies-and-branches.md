# 0027. Identity's copy of companies and branches: events through the outbox, newest change wins, creators are given access

Status: Accepted (2026-12-09). Built in Stage 5. Applies [0001](0001-service-boundaries.md) and [0005](0005-transactional-outbox.md); the scope it feeds is described in [0026](0026-where-a-person-may-work.md).

## Context

Companies and branches belong to Administration. Identity needs them for two things: a person's access (which companies and branches they may use) must have real foreign keys, and every security snapshot must say which of them are switched on, without asking another service on the request path
(0001). Identity therefore keeps a copy, with the same ids, that has to stay current when Administration changes anything, and that can be rebuilt if it ever drifts.

## Decision

- **Administration publishes every change** of a company or branch (created, updated, switched on or off, deleted, restored) as one `OrgChangedEvent` through its outbox, written in the same transaction as the change, so an event exists if and only if the change committed. The state it carries is the state
  *after* the change (code, name, switched on, deleted) and who made it. The delivery is at least once and in no promised order (0005).
- **Identity applies each event on its own** (`POST /internal/v1/org-events`, internal port and API key only), and answers one verdict per event, as the activity ingestion does. The copy keeps whichever change is newest by the time it was made at the source (to the microsecond, so a repeat is not mistaken for a newer
  change): an equal or older event changes nothing, a repeated event is a duplicate. A company or branch that was deleted at the source stays in the copy, marked, so a restore brings every assignment back. A branch whose company the copy does not know yet makes the whole request answer 503, which the outbox treats as an outage
  (it retries without counting a rejection), so a branch can never be stored without its company.
- **The creator is given access.** When an event says a company was created, the person who created it is given every branch of it; for a branch, the branch is added when the person has a list of branches in that company. Nobody is given anything for a change that is not a creation, for the system, or when they already
  may use everything. It is idempotent, so a repeated event adds nothing. (The first administrator uses every company anyway, 0026.)
- **Every applied event makes everyone's snapshot stale** (the change feed names "everyone"), because a company or branch that appears, goes off or comes back changes what many people may use. It is rare, so the cost is a rebuild of the snapshots that are asked for again.
- **A copy can be rebuilt**: an internal endpoint on Administration (`POST /internal/v1/org/republish`) writes a "synced" event for every company and branch, deleted ones included, to the outbox, and the same path applies them. A synced event never gives anyone access.

## Consequences

Identity never calls Administration. A person created a company and may not see it in the header for a moment (until the event has been applied and the snapshot rebuilt); the list of companies shows what the person created at once. A company's code or name changing in Administration reaches the access
form of Identity within seconds. Adding another service that needs the same copy means adding a destination to Administration's outbox and an ingestion endpoint to that service; the event is the same.
