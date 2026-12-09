# 0012. Activity events travel as raw JSON; the receiver judges each one

Status: Accepted (2026-12-09). Built in Stage 2. Refines [0005](0005-transactional-outbox.md).

## Context

The first design sent a batch as a typed list. One malformed event made the whole request fail to bind, so the sender counted a rejection against every event in the batch, including the good ones, and could park them.
A single bad event must never hold up, or condemn, its neighbours.

## Decision

- A batch is `{ "events": [ ... ] }` where each element is carried as raw JSON. The sender needs no schema knowledge of what the receiver accepts, and the receiver is free to refuse any element.
- The Audit service parses, validates, scrubs and stores **each event separately** and answers with one verdict per event, in the same order. A rejection names the JSON path of the problem (`newValues.x: ...`), never framework wording or a stack trace.
- The sender matches verdicts to messages **by position**, so a duplicated or missing event id in a hostile or broken reply cannot mark the wrong message delivered.
- Only events that were *rejected* count an attempt. An outage, a timeout, a 5xx or a 401/403 (a wrong internal key) pauses the destination for everyone and counts nothing ([0005](0005-transactional-outbox.md)).
- Storage is idempotent on `(source_service, event_id)`, so redelivering a batch the receiver already stored is harmless.

## Consequences

The contract is looser at the type level and stricter at run time: the receiver's validator (`ActivityEventValidator`) is the single definition of a valid event, and `IngestionTests` and `ActivityPipelineTests` cover malformed, wrongly typed and duplicate events.
