# 0016. The working context: company, branch and financial period on every request and transactional table

Status: Accepted (2026-12-09). Foundation built in Stage 3B; company and branch selection in Stage 5; the financial period in Stage 5B. Refines [0003](0003-database-topology.md) and
[0004](0004-audit-columns-and-soft-delete.md); builds on [0006](0006-authorization-model.md). The full design is in [`implementation-plan-financial-context.md`](../implementation-plan-financial-context.md), §4.3 to §4.7.

## Context

The client requires company, branch, financial year and financial period to be foundational. Users choose them after sign-in, see them in the header, and find them remembered. Every
API request uses them. Every branch-specific or period-dependent table carries `BranchId` and `FinancialPeriodId` as BIGINT foreign keys. Before a transaction is saved, the backend checks
the user's access, that branch and period belong to the company, that the period is open and not locked, and that the transaction date lies inside it.

The platform already isolated companies (`OrgContext`, the `Company` and `Branch` filters, the write guard), but a row's branch was optional, nothing knew about periods, and no foreign key
may cross a service boundary (0003).

## Decision

- **Four values, three ids.** The working context is company, branch, financial year and financial period. The period identifies its year, so requests and storage carry company, branch and period only.
- **Headers only, validated on every request.** `X-Company-Id`, `X-Branch-Id`, `X-Financial-Period-Id`; never a token, a URL or a body. One middleware in every service checks every header that is sent:
  company and branch against the security snapshot, the period against the period data in the services that hold it. An endpoint declares what it needs (`[RequireOrgContext]`, `[RequireBranch]`,
  `[RequireFinancialPeriod]`); a missing value is a 400, never a silent default.
- **Per browser tab, remembered per user.** Each tab keeps its own context, so two tabs can work in two companies. The server remembers the last branch and period per user and company
  (`user_working_contexts`) and restores them at the next sign-in, on any device.
- **Base entities chosen by purpose.** `AuditableEntity` (global data), `CompanyEntity`, `BranchEntity`, `FinancialPeriodEntity`, `BranchFinancialPeriodEntity`. A table takes the one that matches what it
  is. Global master data and configuration tables carry neither column.
- **The company on every scoped row, and composite keys.** A branch- or period-scoped table also has `company_id`, and its keys are `(branch_id, company_id)` and `(financial_period_id, company_id)`,
  so a row's company, branch and period cannot disagree, whatever wrote the row. The columns are `BIGINT NOT NULL` and indexed. They are stamped from the context on insert, never bound from a
  request and never changed.
- **Keys stay inside their service.** In Administration they reference `branches` and `financial_periods`. Any other service keeps a replica of both, with the same ids, fed by Administration's
  outbox and rebuildable from an internal endpoint, and its keys reference the replica.
- **Reads.** Company and branch filter every query; with no branch selected, only the branches assigned to the user are visible. The period does not filter reads: it is where new transactions
  go and the default filter of a list, so a document can still refer to one in another period.
- **The posting guard, twice.** A command that posts a transaction implements `IPostsToPeriod`, and a decorator refuses it before the handler runs when the period is not Open or the date lies
  outside it. `SaveChanges` checks every period-scoped row again, reading the period with a share lock, so a close waits for writes in flight and nothing is written after it. The failures are
  results with stable codes (`period.not_open`, `period.closed`, `period.locked`, `period.date_out_of_range`, `context.*`).
- **Activity log.** Events and `activity_logs` carry `financial_period_id` where it applies. A context change is one entry per user action, with the old and the new context.

## Consequences

- `IBranchScoped.BranchId` becomes required, and company-wide data uses `CompanyEntity`. No production table used the branch scope before this decision.
- A future module gets the whole mechanism by choosing a base entity and, for commands that post, implementing `IPostsToPeriod`. A schema test and an architecture test refuse a hand-written
  `branch_id` or `financial_period_id`.
- A service other than Administration learns that a period closed when the event reaches its replica, normally within seconds. Its posting guard locks its own replica row. Per-service
  confirmation of a close arrives with the first such service.
- Until a business module exists, the refusal of a transaction in a closed period is proven by tests on a sample table, not shown on a screen.
