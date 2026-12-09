# Architecture decision records

One short file per decision that would be expensive to reverse. Status is *Accepted* once the client or the plan has agreed it. "Built in" says
which stage implements it; a decision can be accepted before it is built.

| # | Decision | Built in |
|---|---|---|
| [0001](0001-service-boundaries.md) | Four processes: gateway, Identity, Administration, Audit | Stage 1 (skeleton) |
| [0002](0002-clean-architecture-and-handlers.md) | Clean Architecture; handlers without a mediator library | Stage 1 |
| [0003](0003-database-topology.md) | Two databases, schema per service, least-privilege roles | Stage 2 |
| [0004](0004-audit-columns-and-soft-delete.md) | Eight audit columns on every table; soft delete | Stage 2 |
| [0005](0005-transactional-outbox.md) | Transactional outbox instead of a message broker | Stage 2 |
| [0006](0006-authorization-model.md) | Cascading permissions, one evaluator, change feed | Stages 3 and 6 |
| [0007](0007-internal-endpoints.md) | Internal endpoints on loopback ports with API keys | Stage 1 |
| [0008](0008-package-and-version-management.md) | Central package management and version pinning | Stage 1 |
| [0009](0009-frontend-design-system.md) | Own design system; shared components only | Stage 1 (rules), Stage 2 on |
| [0010](0010-api-conventions.md) | URL versioning, one error contract, OpenAPI per version | Stage 1 |

New decisions get the next number. Do not edit an accepted record to change its decision; write a new one that supersedes it.
