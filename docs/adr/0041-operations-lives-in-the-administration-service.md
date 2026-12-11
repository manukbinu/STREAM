# 0041. Operations lives in the Administration service, and each of its lists may be shared or branch-wise

Status: Accepted (2026-12-11).

## Decision

**No new service yet.** The first Operations records (customer, payment schedule, terms and conditions, document type, and the emirates) are kept by the Administration service, in `Operations` folders of each of its layers and in its schema. Their public URLs are `/api/v1/operations/...`, grouped by module as every URL is,
so moving them to a service of their own later changes no client. A service of its own would have meant a copy of the branches in another database and some seventy files before the first screen.

**Every entry belongs to the branch that added it** (`BranchEntity`), and the company decides, list by list, whether a branch sees only its own (Operations, Settings, Branch-wise Settings; all off at first). The platform's branch filter stays the default, so code that forgets the choice shows less, never more.

**Shared list screens moved to `@erp/core/records`.** The list, its API base class and their helpers were part of the Administration feature, which another feature may not import. It is an entry of its own so that start-up code, which imports `@erp/core`, does not bring the component library into the first load (0025).

## Consequences

A customer's branch cannot be changed once it is saved. Turning a list branch-wise hides from a branch what the other branches added; turning it off shows everything again. Nothing is moved or lost either way.
