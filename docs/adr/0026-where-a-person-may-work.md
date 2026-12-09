# 0026. Where a person may work: the scope in the security snapshot, the context check on every request, and the working-context API

Status: Accepted (2026-12-09). Built in Stage 5. Refines [0016](0016-working-context.md) and builds on [0006](0006-authorization-model.md), [0021](0021-propagating-permission-changes.md) and [0022](0022-the-working-context-foundation-as-built.md).

## Context

0016 decided that the company, branch and financial period travel in headers, are validated by every service, and are remembered per person; 0022 built the data layer that refuses to read or write without them. Nothing yet put a validated context into a request, said which
companies and branches a person may use, or gave the browser a way to choose and remember them. What a person may *do* is the permission list; this is *where* they may do it. Both have to pass.

## Decision

**The scope is part of the security snapshot.** `SecuritySnapshot.Scope` (an `OrgScope`) lists, for the person, every company they are assigned to (every company for the first administrator, `AllCompanies`), whether each is *usable* (switched on and not deleted), whether they have all of its
branches or a list, and each branch with its own usable flag. A company or branch that is switched off or deleted stays in the scope, marked unusable, so it can still be found and brought back and no assignment is lost; it cannot be selected or read as data. The person's default company and
branch ride along. Identity computes it with one pure function from its assignments and its copy of the companies and branches ([0027](0027-identitys-copy-of-companies-and-branches.md)); it changes the snapshot's version like every other part, so a change reaches every service within seconds
through the change feed that already exists (0021).

**One middleware checks the headers in every service.** After authorization, `OrgContextMiddleware` reads `X-Company-Id`, `X-Branch-Id` and (for its form only, until Stage 5B) `X-Financial-Period-Id` and checks every one that is sent, whatever the endpoint is, so a forged id fails everywhere:
a header that is not one positive whole number is 400 `context.malformed`; a company that is not the person's, or is switched off or deleted, is 403 `context.company_not_authorized` (the three look alike, so the answer tells a stranger nothing); a branch without a company is 400
`context.company_required`; a branch outside the company's branches the person may use, or switched off, is 403 `context.branch_not_authorized`. Then it applies what the endpoint asks for: `[RequireOrgContext]` (a company), `[RequireBranch]` (a company and a branch); a missing one is 400, never
a silent default. What passes becomes the request's `OrgContext`, with the branches the person may use *and that are switched on* as its `BranchAccess`, so a branch that was turned off is masked from a read even for someone assigned to every branch. With no company sent the context stays unset and
scoped data touched anyway fails loudly (0022). `[IgnoreOrgContext]` marks the endpoints that are about the person and not a company (the working context itself, the menu, preferences, sign-in): they never read the headers, so a stale context can always be repaired.

**The working context is served by Administration**, which owns companies and branches: `GET /api/v1/me/working-context` (what the person last worked in, resolved against what they may use today, what is still missing, and the companies they may choose), `GET .../options?companyId=` (that
company's branches, and later its years and periods) and `PUT` (validate, remember, answer with the resolved context). Resolution takes the first match: the company of the most recently used remembered context, else the person's default, else the only one; then in that company the remembered branch,
else the default, else the only one. Anything left is `missing`, never guessed. What is remembered is one row per person and company (`user_working_contexts`: the last branch, later the last period, and when). One `ChangeWorkingContext` activity is recorded per real change, with the previous and the new
selection, so the log reads "from ... to ...". The endpoints go through the gateway on a route more specific than Identity's `/api/v1/me/**`.

**The tab holds its own choice.** The store (`WorkingContextStore`) keeps the company and branch of this tab in `sessionStorage` (private to a tab, gone when it closes, ignored if another person wrote it), so a reload stays where it was and two tabs can work in two companies. The server's memory is only
where a new tab or the next sign-in starts. Every change is sent to the server and the header shows what the server resolved, not what was clicked. The tab's choice is checked again when the tab returns to the front, when a response carries a different `X-Authz-Version` (the person's access may have
changed), and when the server refuses a request because of its context (`context.*`); if it is no longer allowed the store starts again from what the server resolves and says so. A choice that is changed closes every open modal, drops `?view=` and `?edit=` from the address, announces the change to screen
readers, and makes every list load again (they read `WorkingContextStore.key`). When something is missing the person is asked in one dialog, once for the same gap; on a phone one button stands for the four selects and opens the same dialog.

**Who gets access.** The first administrator is made with `has_all_companies_access`, which nothing in the application can set, so they can use every company including the ones they create. Everyone else gets access from an administrator, or automatically to what they create (0027). An administrator
can give only what they themselves have: companies and branches inside their own scope, roles whose every permission they hold. What they cannot manage in a person's access is kept exactly as it is by a save, and a person with access outside the administrator's scope cannot be managed by them.

## Consequences

A permission is never enough to reach another company's data: the scope is checked in every service before a handler runs, and the data layer still refuses an unset context. The snapshot grows with the number of companies and branches a person has (dozens, not thousands). A company or branch created
or switched off becomes visible in the scope after the event reaches Identity and the snapshot is rebuilt, normally within seconds (the header may take a moment to offer a company that was just added; the creator sees it in their own list at once). Stage 5B adds the financial period to the same three calls
and the same middleware check; the period header is only checked for its form until then.
