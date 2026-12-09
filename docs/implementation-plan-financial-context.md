# Financial periods, branches and the working context: implementation plan

**Status: approved on 2026-12-09 with the recommended decisions D1 to D6. Folded into [`implementation-plan.md`](implementation-plan.md); the decisions are recorded in [ADR 0016](adr/0016-working-context.md) and [ADR 0017](adr/0017-financial-years-and-periods.md). Nothing here is built yet: Stage 3B starts after Stage 3 is committed.**

This plan adds your "Financial Period and Branch Management" requirements to the build. It amends the approved plan ([`implementation-plan.md`](implementation-plan.md)), which now
carries its decisions, tables and stages; this document keeps the full design, the business rules and the files each stage touches.

It is not a new business module. Financial years and periods sit inside Administration and everything else is foundation, so the rule "no module beyond Administration and Settings
without approval" is kept.

Sections 1 to 3 summarise the change and the decisions taken. Section 4 is the design, section 5 the stages, section 7 the business rules accepted as working assumptions. "Requirement 6" means section 6 of your
requirement text; "approved plan §5" means the existing plan.

---

## 1. In short

Your requirement turns company, branch, financial year and financial period into one **working context**: the user chooses it in the header, every request carries it, the backend
validates it, and every transactional table records it. In build terms that is five pieces.

| Piece | What it is | Where it lands |
|---|---|---|
| Financial calendar | Financial years and periods per company, with Draft, Open, Closed, Locked and reopening, under Administration → Basic → Financial Management | New Stage 5B |
| Working context | Company, branch, year and period chosen in the header, remembered per user, sent with every request, validated by the backend | Header in Stage 4, company and branch in Stage 5, year and period in Stage 5B |
| Table standard | Base entities that give a table `branch_id` and/or `financial_period_id` with foreign keys, indexes, automatic stamping and write guards | New Stage 3B |
| Posting checks | The eight validations of requirement 6, applied by the platform so that no module can skip one | Stage 3B (the engine), Stage 5B (real periods) |
| Activity log | `financial_period_id` on every entry where it applies; year, period and context-change events | Stage 3B (column), Stages 5, 5B and 7 (events and screen) |

The stage sequence becomes: 1 done, 2 done, 3 in progress, **3B new**, 4 extended, 5 extended, **5B new**, 6 extended, 7 extended, 8 unchanged, 9 extended. Two new gates, same rule: I stop
after each and wait for your go-ahead.

## 2. Where the build is today (read from the code on 2026-12-09)

| Area | State | Consequence for this plan |
|---|---|---|
| Stages 1 and 2 | Committed | The foundation this builds on exists: `AuditableEntity`, `ErpDbContext`, `OrgContext`, the write guard, the activity pipeline |
| Stage 3 | In progress and uncommitted: login, tokens, the permission catalog, the evaluator and the security snapshot were being written while I read | This plan does not alter Stage 3, and Stage 3B starts only after Stage 3 is committed |
| Company and branch scope | Already designed in: `OrgContext` carries a company and an optional branch, the headers `X-Company-Id` and `X-Branch-Id` are defined, the `Company` and `Branch` query filters and the write guard exist and are tested | The financial period joins the same mechanism. Nothing is built beside it |
| Not built yet | Companies, branches, user-to-branch access, the middleware that validates the headers, the Angular shell | They were planned for Stages 4 and 5 and now arrive in their final shape, with no rework |

Three things in today's foundation do not meet the requirement and change in Stage 3B. No production table uses the branch scope yet, so changing them now costs only test updates.

| Today | Requirement | Change |
|---|---|---|
| `IBranchScoped.BranchId` is nullable; a null means "company-wide row" | `BranchId` is a BIGINT foreign key on every branch-specific table (requirement 3) | The branch becomes required on branch-scoped tables. Company-wide data uses the company-only base instead |
| With no branch selected, the `Branch` filter shows every branch of the company, whether or not the user is assigned to it | Records are filtered by authorized branch access (requirement 5) | With no branch selected, only the branches the user is assigned to are visible |
| The activity event and `activity_logs` have no financial period | The log captures `FinancialPeriodId` where applicable (requirement 8) | A new column, carried through the whole pipeline |

**Checked against the local PostgreSQL (17.12).** I ran the database design of sections 4.2 and 4.4 in one transaction on `mainDB_test`, acting as the real roles, and rolled it back, so
nothing was left behind.

| Claim in this plan | Result |
|---|---|
| The owner role can install `btree_gist` from a migration | Yes: it is a trusted extension and `erp_main_owner` owns the database |
| The application role can write under the exclusion constraints, with no rights on the schema the extension lives in | Yes |
| Overlapping years or periods of one company are refused; the same dates in two companies are allowed; a soft-deleted row no longer blocks its dates | Yes, including two periods that share a single day |
| The composite keys refuse a period placed in another company's year, and a transaction row that names another company's branch or period | Yes, all three |
| The application role can take the share lock the posting guard relies on | Yes |

Not checked there, because it needs two connections on committed data: a close waiting for a write in flight. That is a Stage 3B test.

## 3. Decisions (accepted on 2026-12-09)

All six were accepted as recommended, and section 4 is written on that basis.

| # | Question | Decision | Why | The alternative, not taken |
|---|---|---|---|---|
| D1 | Does a financial year belong to one company, or is one definition shared by several companies? | One company per year (`company_id` on the year). | Open, Closed and Locked are per company by nature: one company closes December while another has not. A shared definition needs a second pair of tables to hold each company's status. Requirement 3 also speaks of "the selected company's financial year". | Shared definitions add `company_financial_years` and `company_financial_periods`, and every status and foreign key points at those. Noticeably more work in Stage 5B, and a second screen to assign years to companies. |
| D2 | `BranchId` and `FinancialPeriodId` must be foreign keys, but branches and periods live in Administration's schema, and no foreign key may cross a service boundary ([ADR 0003](adr/0003-database-topology.md)). | Inside Administration they reference the real tables. A future module's service holds a small replica of the two tables (same ids), kept current by Administration's outbox, and its keys reference the replica. | Every column stays a real foreign key and every schema stays movable to its own database. Identity's copy of companies and branches was already planned this way. | Cross-schema keys are simpler today and tie every module to one database for good. |
| D3 | Requirement 3 names two columns. Should those tables also carry `company_id`? | Yes. | Company isolation without a join, and composite keys that make "this branch and this period belong to this company" a guarantee of the database, not only a check in code. | Without it, "the branch belongs to the selected company" rests on application code alone. |
| D4 | Is the working context one per user, or one per browser tab? | Per tab, with the last choice remembered on the server per user and company. | The approved plan keeps the company out of the access token so that two tabs can work in two companies. A new tab or a new sign-in starts from the remembered choice. | One context for all tabs: switching in one tab switches the others, and the two-company case goes away. |
| D5 | Where does the work go? | Two new gates, **3B** (foundation, backend only) and **5B** (Financial Management), plus additions to Stages 4, 5, 6, 7 and 9. | The foundation has to precede everything built on it, and Stage 5 is already the largest stage. | Folding 5B into Stage 5 gives you one very large review instead of two. |
| D6 | Does the selected period hide the records of other periods? | No. Company and branch isolate data. The period is where a new transaction is posted and the default filter of a list. | Documents refer across periods (a January receipt for a December order). Hiding at the data layer would break those links. | A hard filter is possible, but every cross-period lookup then needs an explicit exemption. |

---

## 4. Design

### 4.1 Who owns what

| Concern | Owner | Public URL |
|---|---|---|
| Financial years, financial periods and their life cycle | Administration | `/api/v1/administration/financial-years`, `/api/v1/administration/financial-periods` |
| The user's working context: what can be chosen, the last choice, changing it | Administration | `/api/v1/me/working-context` (a gateway route more specific than Identity's `/api/v1/me/**`) |
| Which companies and branches a user may use | Identity (`user_org_access`, published in the security snapshot) | unchanged |
| Validating the context of a request | Every service, through one shared middleware | none |
| `financial_period_id` in the activity log | Audit | unchanged |

Administration serves the working context because it already owns companies and branches, will own years and periods, and receives the user's company and branch scope in the security
snapshot like any other service. Identity could only do it by calling Administration, which [ADR 0001](adr/0001-service-boundaries.md) forbids on a request path.

### 4.2 Financial years and periods

Two tables in `mainDB.administration`, both with the eight audit columns and soft delete.

| Table | Columns | Constraints |
|---|---|---|
| `financial_years` | `company_id`, `code`, `name`, `start_date`, `end_date`, `status`, `is_active`, `status_changed_at`, `status_changed_by` | Foreign key to `companies`. Unique `(company_id, code)` among live rows. `end_date > start_date`. No two live years of one company overlap. Alternate key `(id, company_id)` |
| `financial_periods` | `company_id`, `financial_year_id`, `sequence_number`, `code`, `name`, `start_date`, `end_date`, `status`, `is_active`, `status_changed_at`, `status_changed_by` | Foreign key `(financial_year_id, company_id)` to `financial_years (id, company_id)`, so a period can never sit in another company's year. Unique `(financial_year_id, sequence_number)` and `(financial_year_id, code)` among live rows. `end_date >= start_date`. No two live periods of one company overlap. Alternate key `(id, company_id)` |

- **Dates are calendar dates** (`date` in PostgreSQL, `DateOnly` in C#), not timestamps. A transaction's date is compared with them directly, so there is no time-zone arithmetic to get wrong.
- **Overlap is refused twice.** The handler refuses it with a message on the date field, and PostgreSQL refuses it with an exclusion constraint, so two administrators saving at the same
  moment cannot both succeed. The constraint needs `btree_gist`, a standard extension the migration installs (it is a trusted extension, so the owner role may do so).
- A period must lie inside its year, and a year's dates cannot be changed in a way that leaves a period outside it.
- `status_changed_at` and `status_changed_by` let a list show "closed by Ada on 3 January" without asking the Audit service. The full history is in the activity log.

```sql
ALTER TABLE administration.financial_periods ADD CONSTRAINT ex_financial_periods_no_overlap
  EXCLUDE USING gist (company_id WITH =, daterange(start_date, end_date, '[]') WITH &&) WHERE (is_deleted = false);
```

**Life cycle.** The same four states and four verbs for a year and for a period.

```
Draft ──open──► Open ──close──► Closed ──lock──► Locked
                 ▲                 │                │
                 └─────reopen──────┘                │
                 └──────────reopen (locked)─────────┘
```

| Action | From → to | Permission | Conditions |
|---|---|---|---|
| Open | Draft → Open | `open` | Year: it has periods and they cover it from its first day to its last without a gap. Period: its year is Open |
| Close | Open → Closed | `close` | Year: every one of its periods is Closed or Locked |
| Lock | Closed → Locked | `lock` | Year: its periods are locked in the same transaction |
| Reopen | Closed → Open | `reopen` | A reason is required. Period: its year is Open |
| Reopen a locked one | Locked → Open | `reopen-locked` | A reason is required. Period: its year is not Locked |
| Activate, deactivate | no status change | `edit` | Not while Open. An inactive year or period is not offered in the header and accepts no transaction |
| Edit | no status change | `edit` | Draft: every field. Open: the name only. Closed or Locked: nothing |
| Delete, restore | no status change | `delete`, `restore` | Only while Draft. There is no way back to Draft, so "Draft" means "never opened" |

What a status means for transactions: **Open** accepts them, subject to permissions. **Draft, Closed and Locked** accept none. The conditions above are business rules I had to assume;
they are listed for your confirmation in section 7.

**Creating a year generates its periods.** Monthly by default, quarterly, or none (add them by hand). A generated period gets sequence 1 to n, a code such as `2026-12` and a name such as
`December 2026`. Periods run from the year's start date in whole months, and the last one ends on the year's end date. All start as Draft and can be changed until the year is opened.

**Endpoints** (Administration; all need a company in the context, none needs a branch or period):

```
GET    /api/v1/administration/financial-years                  list for the active company: paging, sorting, filter by status and active
GET    /api/v1/administration/financial-years/{id}             one year with its periods
POST   /api/v1/administration/financial-years                  create, with the period pattern: monthly, quarterly or none
PUT    /api/v1/administration/financial-years/{id}             edit
DELETE /api/v1/administration/financial-years/{id}             soft delete          POST .../{id}/restore
POST   /api/v1/administration/financial-years/{id}/activate    and  .../deactivate
POST   /api/v1/administration/financial-years/{id}/open        and  .../close, .../lock, .../reopen (body: the reason)

The same set under /api/v1/administration/financial-periods, with a filter by financial year.
```

Every write sends the row version it was based on, so acting on a stale screen returns a conflict, as everywhere else.

### 4.3 The working context

**What it is.** Four values: company, branch, financial year, financial period. The year is how a person finds the period; the period alone identifies it. So the server stores and
receives three ids (company, branch, period) and derives the year.

**How it travels.** In request headers only, as the approved plan §5 already says: `X-Company-Id` and `X-Branch-Id` (defined today) and `X-Financial-Period-Id` (new). Never in a token,
a URL or a request body.

**Where it is kept.**

| Where | What | Why |
|---|---|---|
| The browser tab (memory, mirrored in `sessionStorage`, cleared at sign-out) | The context this tab works in | A refresh keeps it. Two tabs can work in two companies |
| The server: `administration.user_working_contexts` | Per user and company: the last branch, the last period, and when | "Remember the last selection": the next sign-in, on any device, starts where the user left off, and switching back to a company restores the branch and period used there |

**API.**

```
GET /api/v1/me/working-context                        the resolved context, the companies the user may choose, and what is still missing
GET /api/v1/me/working-context/options?companyId=...  that company's branches (only those the user may use) and its years with their periods
PUT /api/v1/me/working-context                        { companyId, branchId, financialPeriodId }: validates, remembers, records the activity, returns the resolved context
```

```json
{
  "current": {
    "company":         { "id": 1001, "code": "ABC", "name": "ABC Company" },
    "branch":          { "id": 1010, "code": "DXB", "name": "Dubai Branch" },
    "financialYear":   { "id": 1040, "code": "FY2026-27", "name": "2026–2027" },
    "financialPeriod": { "id": 1052, "code": "2026-12", "name": "December 2026", "startDate": "2026-12-01", "endDate": "2026-12-31", "status": "Open" }
  },
  "missing": [],
  "companies": [{ "id": 1001, "code": "ABC", "name": "ABC Company" }]
}
```

**How the context is resolved at sign-in** (the first match wins):

| Value | Order |
|---|---|
| Company | The last one used, if still allowed and active; else the user's default; else the only one |
| Branch | The last one used in that company; else the user's default; else the only one |
| Period | The last one used in that company, if still selectable; else the Open period that contains today; else the latest Open period; else the latest selectable period |

Whatever cannot be resolved is returned in `missing`, and the header asks for it.

**What can be selected.** Companies and branches that are in the user's scope and active. Years and periods that are active and not Draft. A Closed or Locked period can be selected,
to look at its data: it is shown as closed and accepts no writes.

**Validation on every request.** One shared middleware in every service, after authentication:

| Check | Failure |
|---|---|
| A context header is a positive whole number | 400 `context.malformed` |
| The company is in the user's scope and active | 403 `context.company_not_authorized` |
| The branch belongs to that company, is in the user's scope and is active | 403 `context.branch_not_authorized` |
| The period belongs to that company, is active and is not Draft | 422 `context.period_unavailable` |
| The endpoint needs a company, branch or period and none was sent | 400 `context.company_required`, `context.branch_required`, `context.period_required` |

- An endpoint declares what it needs with `[RequireOrgContext]`, `[RequireBranch]` or `[RequireFinancialPeriod]`. A missing header is a 400, never a silent default.
- Every header that is sent is checked, even when the endpoint does not need it, so a forged id fails everywhere.
- The data layer still throws when scoped data is touched with no context, so a forgotten attribute fails loudly instead of leaking.
- Company and branch are checked against the security snapshot, which gains the user's scope in Stage 5 (per company: every branch, or a list). The period is checked by the services
  that hold period data, which today is Administration only; Identity and Audit ignore that header.

### 4.4 The table standard: base entities, `BranchId` and `FinancialPeriodId`

The base entities of requirement 4, in `SharedKernel/Entities`:

| Your name | In code | Adds to the eight audit columns |
|---|---|---|
| BaseEntity | `AuditableEntity` (exists today; the name is kept) | nothing |
| (not in your list) | `CompanyEntity` | `CompanyId` |
| BranchEntity | `BranchEntity` | `CompanyId`, `BranchId` |
| FinancialPeriodEntity | `FinancialPeriodEntity` | `CompanyId`, `FinancialPeriodId` |
| BranchFinancialPeriodEntity | `BranchFinancialPeriodEntity` | `CompanyId`, `BranchId`, `FinancialPeriodId` |

```csharp
public interface ICompanyScoped                          { long CompanyId { get; } }          // exists
public interface IBranchScoped          : ICompanyScoped { long BranchId { get; } }           // exists; the branch becomes required
public interface IFinancialPeriodScoped : ICompanyScoped { long FinancialPeriodId { get; } }  // new

public abstract class CompanyEntity               : AuditableEntity, ICompanyScoped   { public long CompanyId { get; private set; } }
public abstract class BranchEntity                : CompanyEntity, IBranchScoped      { public long BranchId { get; private set; } }
public abstract class FinancialPeriodEntity       : CompanyEntity, IFinancialPeriodScoped { public long FinancialPeriodId { get; private set; } }
public abstract class BranchFinancialPeriodEntity : BranchEntity, IFinancialPeriodScoped  { public long FinancialPeriodId { get; private set; } }
```

`ErpDbContext` applies the conventions from the interfaces, as it does today for the audit columns, so a table cannot get the column without the rest:

| Column | The convention gives it |
|---|---|
| `branch_id` | `BIGINT NOT NULL`; foreign key `(branch_id, company_id)` to the branch table `(id, company_id)`; an index; delete restricted |
| `financial_period_id` | `BIGINT NOT NULL`; foreign key `(financial_period_id, company_id)` to the financial period table `(id, company_id)`; an index; delete restricted |
| Both | Set by the platform from the validated context when the row is inserted; never bound from a request body; never changed afterwards |

**Why the composite keys.** With `company_id` in both keys, a row's company, branch and period cannot contradict each other, whatever wrote the row, raw SQL included. That is
requirement 3's "the branch belongs to the selected company" and "the period belongs to the selected company's financial year" held by the database itself.

**What the keys reference** (decision D2). In Administration's schema, the real `branches` and `financial_periods`. In any other service's schema, that service's replica
(`org_branches`, `org_financial_periods`: the same ids, with code, name, dates, status and active flag), fed by Administration's outbox and rebuildable from an internal endpoint. A
service's `DbContext` states which entity is its branch table and which its period table; a model that has a branch-scoped entity and names no branch table fails at start-up.

**Which base each table uses** is decided per table, as requirement 4 asks. For everything in Stages 1 to 9:

| Tables | Base | Reason |
|---|---|---|
| `companies`, `users`, `roles`, the permission tables, sessions, tokens, `system_settings`, themes, appearance, media, the outbox | `AuditableEntity` | Global master, security or technical data. A branch or period column would be misleading |
| `branches`, `financial_years`, `company_settings` | `CompanyEntity` | They belong to a company. They are not records made in a branch or a period |
| `financial_periods` | `CompanyEntity`, plus its year | It is the period |
| `user_org_access`, `user_working_contexts` | Their own columns, branch and period optional | An assignment and a remembered choice, where "none" has a meaning |
| `activity_logs` | Plain `company_id`, `branch_id`, `financial_period_id`, no foreign keys | It lives in a separate database. The values are a record of what was, not a reference |
| None yet | `BranchEntity`, `FinancialPeriodEntity`, `BranchFinancialPeriodEntity` | First used by the first business module (purchase orders, stock movements, journal entries). Until then they are proven on a sample transactional table in the persistence tests' own schema, on real PostgreSQL |

**What stops a future module from drifting:**

- A schema test reads the real database: every `branch_id` or `financial_period_id` column in any service schema is `BIGINT NOT NULL`, has its foreign key and index, and sits beside a
  `company_id`. The exceptions in the table above are an explicit allow-list.
- An architecture test: an entity with a property named `BranchId` or `FinancialPeriodId` must implement the interface, so nobody hand-writes the column without the guard. A
  period-scoped entity must state its transaction date, or name the parent record that does.

### 4.5 Isolation on reads and writes

| | Company | Branch | Financial period |
|---|---|---|---|
| Read | Global named filter (exists) | Global named filter, revised: the selected branch; with none selected, only the branches the user is assigned to | No global filter (decision D6). A list uses the selected period as its default through one shared query helper and may widen it; a record in another period stays reachable by its link |
| Insert | Stamped; another company is refused (exists) | Required and stamped; another branch is refused | Required and stamped; must be Open and must contain the transaction's date |
| Update, delete | The row must belong to the active company and cannot be moved (exists) | The row must belong to the selected branch, or with none selected to an assigned one; it cannot be moved | The row's own period must be Open; it cannot be moved to another period |
| Background work | System scope with an allow-listed reason (exists) | The same | The same; the job names the period itself |

The user's assigned branches reach the data layer in `OrgContext`, which gains two members: the selected period and the set of assigned branches.

### 4.6 The posting checks of requirement 6

| # | Your check | Enforced by | Failure |
|---|---|---|---|
| 1 | The user may access the company | Context middleware, from the security snapshot | 403 `context.company_not_authorized` |
| 2 | The user may access the branch | The same | 403 `context.branch_not_authorized` |
| 3 | The branch belongs to the company | The same, and the composite foreign key | 403 `context.branch_not_authorized` |
| 4 | The period belongs to the company | The same, and the composite foreign key | 422 `context.period_unavailable` |
| 5 | The transaction date falls inside the period | Posting guard | 422 `period.date_out_of_range`, reported on the date field |
| 6 | The period is open | Posting guard | 422 `period.not_open` (Draft or inactive), `period.closed` |
| 7 | The user has the permission for the operation | `[HasPermission]` | 403 `auth.permission_denied` |
| 8 | The period is not locked | Posting guard | 422 `period.locked` |

The **posting guard** runs twice, so that a check cannot be forgotten:

1. **Before the handler.** A command that posts a transaction implements `IPostsToPeriod` and names its date. A decorator in the handler pipeline checks 5, 6 and 8 and returns the
   failure as a `Result`, with a message a person can act on: "December 2026 is closed. Transactions cannot be created or changed in a closed period."
2. **In `SaveChanges`,** for every period-scoped row, whichever handler wrote it. The guard reads the period row with a share lock inside the writing transaction. A close that is in
   flight therefore waits for writes already under way, and once it commits nothing more can be written. This is the backstop; it throws, and the error contract maps it to the same codes.

A property can be marked as settlement data (an invoice's paid amount, for example), which may still change after its period closes. Everything else on the row is frozen.

### 4.7 Activity logging

- `ActivityEvent`, `ActivityRecord` and `activity.activity_logs` gain `financial_period_id` (nullable, indexed with the time). Ingestion validates and stores it. An event without it stays valid.
- It is filled **where it applies**: the record belongs to a period (the value comes from the row), the event is about a year or period, or it is a context change. A change to a
  company or a user carries none, because "changed while December was selected" would mislead.
- Every entry already carries user, company, branch, module, section, activity type, entity, record id, time and old and new values, which covers the rest of requirement 8.

| Your item | Recorded as |
|---|---|
| Financial year or period created or modified | The automatic `Create` and `Update` on `FinancialYear` and `FinancialPeriod`, with old and new values |
| Financial year opened, closed, locked, reopened | `OpenFinancialYear`, `CloseFinancialYear`, `LockFinancialYear`, `ReopenFinancialYear` |
| Financial period opened, closed, locked, reopened | `OpenFinancialPeriod`, `CloseFinancialPeriod`, `LockFinancialPeriod`, `ReopenFinancialPeriod` |
| User changed active company, branch or financial period | `ChangeActiveCompany`, `ChangeActiveBranch`, `ChangeActiveFinancialPeriod`: one entry per action, named after the outermost value that changed, with the whole old and new context (ids and names) |

- A reopen entry carries the reason.
- **A status change cannot happen without its log entry.** The entry is raised by the entity's own method (`Close()`, `Lock()`), not by the handler, and written in the same save. The
  status columns are left out of the generic `Update`, so one action makes one entry. Future modules use the same small mechanism for approve, post and cancel.
- Restoring the remembered context at sign-in is not a change and is not logged; the sign-in itself already is.

### 4.8 Permissions and menu

```
Administration
   Basic      Company · Branch · User · Role
              Financial Management
                 Financial Year
                 Financial Period
   Activity   Activity Log
   Report     (to be defined)
   Settings   (to be defined)
```

- The catalog is module → section → menu → page, so your recommended structure fits as it is: a menu `financial-management` with the pages `financial-year` and `financial-period`.
  Permission codes look like `administration.basic.financial-management.financial-period.close`.
- Five new actions, as rows: `open`, `close`, `lock`, `reopen`, `reopen-locked`. The two pages get the usual record actions plus these.
- They are added to the Administration manifest and to the `PermissionCodes` constants; the migrator writes them into the catalog, and the System Administrator role covers them
  automatically because it is granted at the module root.
- The role permission matrix of Stage 6 shows them without change, since actions are data. The rule that nobody grants what they do not hold applies to them as to any other.
- Navigation gains one level: a menu with several pages shows them as children.

### 4.9 Angular

**The header.** The top bar is a glass layer; the four selectors are compact neumorphic chips on it, each a caption and a value.

```
┌ top bar ─────────────────────────────────────────────────────────────────────────────────────────────────┐
│ [logo]   COMPANY           BRANCH            FINANCIAL YEAR    PERIOD                                       │
│          ABC Company ▾     Dubai Branch ▾    2026–2027 ▾       December 2026 ● Open ▾          ☾   (user)  │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Behaviour | Rule |
|---|---|
| Space | A value with only one possible option is shown as text, not as a control. Below desktop width, company with branch and year with period merge into two chips; on a phone, one button opens a full-screen sheet with the four selectors |
| Cascade | Changing the company reloads its branches, years and periods and proposes that company's remembered branch and period. Changing the year proposes a period of that year |
| Still valid? | Every change is sent to the server, which answers with the resolved context. If the period is no longer available for the new company or branch, the header stays open on the period selector and asks for one (requirement 7) |
| Status | The period chip shows Open, Closed or Locked with a badge and an icon, never by colour alone |
| While a record is open | The header is behind the modal and cannot be reached, so a context cannot change under an unsaved form |
| After a change | The current list reloads, an open `?view=` or `?edit=` link is dropped, and the change is announced to screen readers |

**Sign-in.** The remembered context is restored without a question. A dialog with the four selectors appears only when something is missing: a first sign-in with several companies, or a
remembered value that no longer exists. On a new installation the header guides the first run: no company yet, then no branch, then no financial period, each with a link for those who
may create one. Pages that need no context (Administration, Settings) work throughout.

**Core (`@erp/core`).**

- `WorkingContextStore`: the context as signals, loading and changing it, the per-tab copy.
- An interceptor adds the three headers to API requests.
- A route guard for pages that need a company, a branch or a period: it opens the selection dialog instead of showing a broken page.
- A response with a `context.*` code makes the store re-read the context; a `period.*` code shows the server's message and refreshes the period's status. The context is also re-read
  when the tab regains focus and when the snapshot version header says the user's access changed.
- A small gate for buttons, beside the permission checker: a create or edit button of a period-dependent screen is disabled with the reason ("December 2026 is closed") when the selected
  period is not Open. Convenience only; the backend decides.

**Screens (`features/administration`).** Both follow the modal-first rule: a list page, one form component and one `defineRecordModal` definition, View and Edit linkable.

| Screen | List | Record modal | Actions |
|---|---|---|---|
| Financial Year | Code, name, start, end, status, active, number of periods; filters for status and active | Code, name, start date, end date, period pattern (create only), active. View has two tabs, Details and Periods, so the size is `xl` | Open, Close, Lock, Reopen as buttons with a confirm dialog; Reopen asks for the reason |
| Financial Period | Filtered by year (default: the year in the header). Sequence, code, name, start, end, status, active | Year, sequence, code, name, start date, end date, active | The same four |

**Shared library (`@erp/ui`), added first as the rule requires.**

| Stage | Component |
|---|---|
| 4 (moved forward from Stage 5) | `erp-select` with a compact chip variant, `erp-popover`, `erp-status-badge` |
| 5B | `erp-date-picker`; whichever of `erp-number-input`, `erp-switch` and `erp-textarea` Stage 5 has not yet built; a confirm dialog that asks for a required reason; action presets and icons for open, close, lock and reopen |

Every one gets its UI-kit entry, unit test and axe check, in light and dark and at each effects level, like any other component.

---

## 5. Stages

| # | Stage | Adds | Gate adds |
|---|---|---|---|
| 3 | Authentication and the authorization engine (in progress) | Nothing | Nothing |
| **3B** | **Working-context foundation** (new, backend only) | The base entities and interfaces of 4.4. `OrgContext` with the period and the assigned branches. The column, key and index conventions; the revised `Branch` filter; the write guard for branch and period; the posting guard with a period lookup interface. Named activities raised by an entity. `financial_period_id` through the event contract, the recorder, ingestion and `activity_logs` (one Audit migration). The header name and the problem codes. A sample transactional table in the persistence tests' schema. ADR 0016 and the docs | The schema test proves the columns, keys and indexes. Guard tests prove: stamping; refusal with no branch or period; refusal in Draft, Closed, Locked and inactive periods and outside the dates; a close waits for a write in flight and nothing is written after it (two connections). A period-scoped change reaches `activitylog` with its period. Every existing test still passes |
| 4 | Login page and UI foundation | The header context bar in place of the planned company and branch switcher: its look and behaviour, every state in the UI kit, the empty state in the shell. `erp-select`, `erp-popover` and `erp-status-badge` move here from Stage 5 | Screenshots of the header in light and dark at desktop, tablet and phone widths, in each state. It works by keyboard alone. Axe checks |
| 5 | Administration module | As planned: `user_org_access`, the scope in the security snapshot, Identity's replica of companies and branches. New: the context middleware with `[RequireOrgContext]` and `[RequireBranch]`; the `(id, company_id)` key on `branches`; `user_working_contexts`; the working-context endpoints for company and branch; the gateway route; the Angular store, interceptor, guard and selection dialog; the context-change activities; the extra navigation level; a time zone on Company (rule R14) | A forged or foreign company or branch header is refused on every scoped endpoint (the planned generic test, extended to branches). The context survives sign-out and a second browser. Two tabs work in two companies |
| **5B** | **Financial Management** (new) | `financial_years` and `financial_periods` with their constraints. The life cycle in the domain. The endpoints of 4.2. The catalog entries and the five actions. The period lookup with its lock; `[RequireFinancialPeriod]`. The working context completed with year and period. The life-cycle activities. The Financial Year and Financial Period screens; `erp-date-picker`. The period replica for future services, on the kit and transport Stage 5 proves for Identity. ADR 0017 | The life-cycle table as unit tests. Each transition refused without its permission. Overlap refused by the handler, and by the database when two saves race. Posting refused as in 4.6, against real periods. Every life-cycle action present in `activitylog` with old and new values, checked with `psql`. End to end: create a year with monthly periods, open, close, reopen with a reason, switch period in the header. Screenshots |
| 6 | RBAC and permission management | The matrix shows the five actions | A user without `reopen-locked` cannot grant it |
| 7 | Activity logging | A period filter and column on the Activity Log screen; the history of one year or period; context-change entries readable as "from … to …" | Filtering by a period returns exactly its entries |
| 8 | UI/UX personalization | Nothing | Nothing |
| 9 | Hardening and client demonstration | Demo data: a company with two branches and a year with twelve periods in mixed states. The demo script covers the header and the life cycle. Regression of the whole context matrix | The demo script runs end to end |

**One limit to state plainly.** Until a business module exists there is no screen on which the client can watch a transaction being refused in a closed period. That behaviour is
proven by integration tests on the sample transactional table, and becomes visible with the first module.

**Order of work.** Stage 3B changes three files Stage 3 is editing now (`ActivityCapturer`, `ActivityTypes`, `AuditAttributes`), so it starts after Stage 3 is committed.

## 6. Requirement by requirement

| Requirement | Covered in | Built in |
|---|---|---|
| 1.1 Financial year management | 4.2, 4.8, 4.9 | 5B |
| 1.2 Financial period management, no overlaps, monthly by default | 4.2, 4.9 | 5B |
| 1.3 Statuses and their rules | 4.2, 4.6 | 3B (guard), 5B |
| 2 Selecting and remembering the context | 4.3, 4.9 | 4, 5, 5B |
| 3 `BranchId` and `FinancialPeriodId` columns and their validation | 4.4, 4.5 | 3B |
| 4 Base entities and EF Core configuration | 4.4 | 3B |
| 5 Branch and period data isolation | 4.3, 4.5 | 3B, 5 |
| 6 Financial period validation | 4.6 | 3B, 5, 5B |
| 7 Header selectors | 4.9 | 4, 5, 5B |
| 8 Activity logging | 4.7 | 3B, 5, 5B, 7 |
| 9 Menu structure | 4.8 | 5, 5B |
| 10 Foundational from the beginning | The whole of 3B precedes all further module work; every later module inherits 4.3 to 4.7 | 3B |

## 7. Business rules I will build on unless you say otherwise

The requirement leaves these open. The project rule is that I do not invent business rules, so each is stated here. They were accepted with the plan on 2026-12-09 as working assumptions; the client can still change any of them before the stage that needs it. None affects Stage 3B.

| # | Rule | Needed by |
|---|---|---|
| R1 | A financial year is managed while working in its company: the Financial Year and Financial Period lists show the company selected in the header. The same year for another company is created there. | 5B |
| R2 | Years of one company may not overlap. Gaps between years are allowed. | 5B |
| R3 | A year can be opened only when its periods cover it completely. | 5B |
| R4 | Creating a year generates monthly periods by default; quarterly or none on request. | 5B |
| R5 | Nobody creates or changes a transaction in a Draft, Closed or Locked period. Closed and Locked differ in who may reopen them. If accountants must post adjustments into a Closed period, that becomes a permission of the Finance module; the guard has the place for it. | 5B |
| R6 | Reopening needs a reason, and reopening a Locked year or period needs its own permission, separate from reopening a Closed one. | 5B |
| R7 | A period opens only in an Open year. A year closes only when all its periods are Closed or Locked. Locking a year locks its periods. Reopening a year reopens no period. | 5B |
| R8 | Periods need not be closed in order: February may stay open after March is closed. | 5B |
| R9 | There is no overlapping adjustment period (a "period 13" inside the last month), because overlaps are forbidden. | 5B |
| R10 | A period's status is company-wide, not per branch. The check requirement 7 asks for on a branch change is still made, so nothing in the header changes if this is ever refined. | 5B |
| R11 | A Closed or Locked period can be selected in the header, read-only. A Draft or inactive one cannot. | 5B |
| R12 | Once opened, a year or period can only be renamed and can no longer be deleted. It can be deactivated when it is not Open. | 5B |
| R13 | After sign-in the remembered context is restored without a question; the selection dialog appears only when something is missing. | 5 |
| R14 | "Today", used to propose a period, is the company's local date, so Company gets a time-zone field. Until it is set, UTC is used. | 5 |
| R15 | Menu labels are singular, as in your list (Company, Branch, User, Role). The catalog currently says Companies, Branches, Users, Roles. | 5 |
| R16 | In future modules, a list of period-dependent records shows the selected period by default and can be widened to the year. | First business module |

## 8. Risks

| Risk | Handling |
|---|---|
| A write slips into a period while it is being closed | The guard locks the period row in the writing transaction and the close waits for it; proven by a two-connection test |
| In a future service, period status lags behind Administration | That service locks its replica row, and a close reaches it when the event is applied, normally within seconds. The Financial Period screen will show per-service confirmation once a subscriber exists. Written into [ADR 0016](adr/0016-working-context.md) so the first module does not have to invent it |
| `btree_gist` is unavailable on some host | It ships with PostgreSQL and works here with the real roles (section 2). The fallback is a constraint trigger with the same guarantee |
| The header becomes crowded | Compact chips, the collapse rules of 4.9, single options shown as text; judged from screenshots at the Stage 4 gate |
| Changing what the branch scope means (nullable to required) | No production table uses it. Its tests change in the same stage |
| A collection inside a global query filter (assigned branches) behaves differently from a single value | Proven first thing in Stage 3B by the isolation tests on real PostgreSQL |
| Scope creeping into accounting | Section 9 lists what is left out |

## 9. Not included

- Year-end closing entries, opening balances, carry-forward: Finance module.
- Posting adjustments into a closed period, and adjustment periods (rules R5 and R9).
- Period status per branch (rule R10).
- A per-module "what blocks this close" checklist, such as unposted documents. The close action gets the hook when the first module needs it.
- A production subscriber of the period replica, and the per-service close confirmation: both arrive with the first business module, which is their first user.
- Any business module. This plan stops at Administration and the foundation.

## 10. Files touched, by stage

**Stage 3B**

- `BuildingBlocks/SharedKernel/Organization/OrgContext.cs`: required `BranchId`; `IFinancialPeriodScoped`; the transaction-date interface; `OrgContext` with period and assigned branches; the period lookup interface.
- `BuildingBlocks/SharedKernel/Entities/`: the four base entities (new file); the settlement-data attribute; named activities on `AuditableEntity`.
- `BuildingBlocks/SharedKernel/Activity/IActivityRecorder.cs`: `FinancialPeriodId` on `ActivityRecord`.
- `BuildingBlocks/Common/Common.Infrastructure/Persistence/ErpDbContext.cs`: conventions, composite keys, the revised `Branch` filter.
- `.../Persistence/Interceptors/`: `OrgWriteGuard` (branch required, period stamped and fixed), `PeriodWriteGuard` (new), `ErpSaveChangesInterceptor`, `ActivityCapturer`, `ActivityEventFactory`; `Outbox/ActivityRecorder.cs`.
- `BuildingBlocks/Common/Common.Application/Messaging/`: `IPostsToPeriod` and the posting decorator.
- `BuildingBlocks/Common/Common.Web/Errors/GlobalExceptionHandler.cs`: the new problem codes.
- `BuildingBlocks/Contracts/`: `ErpHeaders`, `Activity/ActivityEvent`, `Activity/ActivityTypes`, the context problem codes.
- `Services/AuditService/`: `ActivityLog`, its configuration, `IActivityLogStore`, `ActivityLogStore`, `IngestActivityEvents`, one migration.
- Tests: `Persistence.Tests` (`TestModel`, `OrgScopeTests`, `SchemaConventionTests`, `ActivityCaptureTests`, a new `PeriodGuardTests`), `Architecture.Tests/PersistenceConventionRules`, `Audit.Tests/IngestionTests`, `Services.IntegrationTests/ActivityPipelineTests`.

**Stage 4**

- `company-erp-ui/src/app/shared/components/`: `select`, `popover`, `status-badge`; new icons.
- `company-erp-ui/src/app/layout/context-bar/`; its entry in `features/dev/ui-kit`.

**Stage 5**

- `Contracts/Security/SecuritySnapshot.cs` (the scope); Identity's snapshot builder.
- `Common.Web/Security/`: the context middleware and the two attributes.
- Administration: `Branch` configuration (alternate key), `UserWorkingContext`, the working-context handlers and controller, a migration; `Gateway/appsettings.json` (one route).
- Angular: `core/working-context/` (store, API client, interceptor, guard); `layout` (the bar wired, the selection dialog); the navigation component.

**Stage 5B**

- `Contracts/Authorization/`: the manifest, `PermissionCodes`, the five actions.
- Administration: `Domain/Financial/` (`FinancialYear`, `FinancialPeriod`, the status, the period generator); `Application/Financial/` (commands, queries, validators); `Infrastructure` (configurations, the period lookup, a migration with the two exclusion constraints); `API` (two controllers); the working-context handlers completed.
- `Common.Web/Security/`: `[RequireFinancialPeriod]`. `Gateway/appsettings.json` (two routes).
- Angular: `features/administration/financial-years/` and `financial-periods/`; `shared/components/date-picker`; the context bar's year and period selectors wired.
- Tests: Administration unit and integration tests; the Playwright flow.

## 11. Documents

| Document | Content | When |
|---|---|---|
| [ADR 0016](adr/0016-working-context.md) | The working context: company, branch and financial period on every request and every transactional table. Covers D2 to D6; refines [0003](adr/0003-database-topology.md) and [0004](adr/0004-audit-columns-and-soft-delete.md) | Written on approval |
| [ADR 0017](adr/0017-financial-years-and-periods.md) | Financial years and periods per company, and their life cycle. Covers D1 and the rules of section 7 | Written on approval |
| [`implementation-plan.md`](implementation-plan.md) | The decisions table, §1, §2.2, §2.3, §4.2, §5 (working context), §6 (activity), §7.1 and §7.5 (header and menu), the stage table with 3B and 5B, the assumptions, open questions and risks | Updated on approval |
| `CLAUDE.md` | The rule for branch and period columns, and a pointer to this amendment | Updated on approval |
| `architecture.md`, `database.md`, `ui-library.md` | Brought up to date | As each stage lands |
