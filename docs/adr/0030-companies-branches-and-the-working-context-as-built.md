# 0030. Companies, branches and the working context as built: who sees what, a branch without a foreign key, and one remembered choice per person and company

Status: Accepted (2026-12-09). Built in Stage 5 (Administration service). Builds on [0016](0016-working-context.md), [0022](0022-the-working-context-foundation-as-built.md), [0026](0026-where-a-person-may-work.md) and [0027](0027-identitys-copy-of-companies-and-branches.md).

## Context

Companies and branches are the first records of the Administration service, and the working-context API is the first endpoint that reads a person's scope. The earlier decisions say what the context is; these are the rules of the code that
answers for it, where a choice had to be made.

## Decision

- **Who sees which company.** A company is global master data, so there is no company filter on it: a person with every company sees all of them, anyone else sees the companies in their scope (switched off and deleted ones too, so they can be found and brought back) and the ones they created. Anything
  else is 404 `company.not_found`, the same answer as for a company that does not exist, so a name cannot be discovered by guessing ids.
- **Who sees which branch.** A branch belongs to the company named in `X-Company-Id` (stamped by the platform on insert, never read from a body). A person with every branch of the company sees all of them, including later ones; a person with a list sees that list, whatever the state of its
  branches. Unlike a company, a branch the caller has just created is not added to what they see: Identity adds it to their access when it has applied the event (a second or two), and the answer to their `POST` has the branch meanwhile.
- **A branch has no foreign key to its company.** With one, EF Core saw an unset key (the platform stamps `company_id` only when the row is inserted) and filled it from the company key's sequence. What a branch's company may be is decided by the context middleware (the person works in it), the
  write guard (a new row names no other company) and the company filter (every read stays inside it). The cost is that deleting a company at the very moment a branch is made in it can leave a branch under a deleted company; restoring the company repairs it. A company that still has branches
  is not deleted (409 `company.has_branches`), and a branch cannot be made or restored while its company is deleted or switched off (409 `branch.company_unavailable`), whatever Identity's copy says.
- **A save is the whole form.** `PUT` replaces every field (what it leaves out is no longer kept) and carries the `version` the person read; a stale one is 409 `conflict.stale_record` even if the save would have changed nothing. Switching on or off, deleting and restoring state an end, so a concurrent
  edit makes them start over instead of failing, and asking for the state a record already has changes and logs nothing. Codes are unique case-insensitively among live rows (a deleted record's code can be used again), the database decides a race, and the loser gets the same 409 on `code`.
- **One remembered choice per person and company.** `user_working_contexts` holds the branch (and, from Stage 5B, the period) a person last used in each company, so coming back to a company finds where they were in it; the company used last wins when nothing else says. Its company column is
  `working_company_id`, because the table standard reserves `CompanyId` for rows a company owns. The choice is resolved by a pure function (`WorkingContextResolver`): the remembered one if it can still be used, else the default in the person's scope, else the only one, else it is left for the
  person to choose and reported as `missing`. Reading never changes anything and is never logged; a `PUT` that repeats the last choice writes nothing.
- **Names for the log.** A change of company, branch or period is one activity entry (`ChangeWorkingContext`, Stage 5; replaced by `ChangeActiveCompany`, `ChangeActiveBranch` and `ChangeActiveFinancialPeriod` in 5B, as the amendment says) with the old and new ids and names.
- **Changes travel as events, and can be sent again.** Every change of a company or branch (a phone number included) is one `OrgChangedEvent` written with the change; `POST /internal/v1/org/republish` on Administration's internal port sends a `Synced` event for each of them, deleted ones included.
  A save that changes nothing sends nothing.

## Consequences

The lists and the header agree with what the server will accept, and a person cannot learn that a company exists from the error they get. The cost is the small windows noted above (a new branch reaching a person who holds a list; a branch under a company that was deleted that instant), each bounded and each
repaired by an event or a restore. Adding the year and the period (Stage 5B) adds a column and a resolver rule, not a new mechanism.
