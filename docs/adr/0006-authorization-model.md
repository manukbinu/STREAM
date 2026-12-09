# 0006. Cascading permissions, one evaluator, change feed

Status: Accepted (2026-12-09). Evaluator and snapshot in Stage 3, management screens in Stage 6.

## Context

Permissions exist at module, section, menu, page and action level, from roles and from direct user grants and denials, with a fixed precedence, backend enforcement, and
changes that take effect without signing in again.

## Decision

- **Cascade (chosen by the client).** A grant or deny on a node covers everything beneath it, including pages added later. A node is granted for one action or for all actions.
- **Precedence**, evaluated over the page's whole ancestor chain: explicit user deny, else explicit user grant, else a grant from any active role, else deny.
- **Restrictions are a separate gate** a grant cannot bypass: valid session, active and unlocked account, company and branch in scope and active, module and page enabled, system rows immutable, nobody
  grants what they do not hold, the last administrator cannot be removed. There is no super-user bypass flag.
- **One pure evaluator in Identity.** It returns the flat set of allowed codes (for enforcement) and the reason for each (for the admin screens), so what is shown cannot drift from what is enforced.
  Endpoints check flat codes such as `administration.basic.companies.company.create`.
- **Tokens carry no permissions.** Other services fetch a per-user *security snapshot* from Identity and cache it. Every change stamps the user or role, and each service instance polls a small
  change feed (about every two seconds) to evict. If Identity is unreachable for several minutes, services fail closed.
- Every endpoint declares its access rule; an undeclared endpoint is denied by default and fails an architecture test.

## Consequences

Permission changes are live everywhere within seconds without a broker. Cascading deny is safe by construction: a deny on a module also covers pages added later.
