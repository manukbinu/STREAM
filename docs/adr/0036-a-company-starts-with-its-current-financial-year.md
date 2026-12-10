# 0036. A company starts with its current financial year and period

Status: Accepted (2026-12-10). Refines [0017](0017-financial-years-and-periods.md) and [0031](0031-financial-years-and-periods-as-built.md); builds on [0016](0016-working-context.md) and [0022](0022-the-working-context-foundation-as-built.md).

## Context

A company used to be made with nothing in it, so its header read "No financial year" and "No period" until somebody made a year (which generates its periods), opened it and opened a period. The header offers only a period that is not Draft, so a person could not even choose where to work until those steps were done. The client asked for the current financial year and period to be there by default, and in the seed.

## Decision

- **A company is made with the calendar year that holds today.** `DefaultFinancialYear` (a pure rule, so the awkward days are proved once in a unit test) gives `FY2026`, "Financial year 2026", from 1 January to 31 December. It is made with the entities' own methods, as a person would have: a Draft year with its twelve monthly periods (the generator every year uses), then the year is opened, then the period that holds today. So the year is **Open**, the period of the current month is **Open**, and the other eleven stay **Draft** until somebody opens them. The activity log says it in its usual words: created, then opened, by whoever made the company (the system identity for the seed).
- **"Today" is the day in UTC**, which is how 0031 reads the day until a company has a time zone of its own.
- **It happens in the same save as the company** (`CreateCompanyCommand` calls `FirstFinancialYear.Add`), so a company is never seen without it, and the year is never half made.
- **The write guard lets that through, and nothing else.** The year names its company (`FinancialYear.CreateFor`, and a period names the company of its year), because the company is not yet anybody's working company and nothing can stamp it. `OrgWriteGuard` accepts a new *company-wide* row (never a branch's or a period's) that names a company which is itself new in the same save. It cannot be used from a request: the id of a company that does not exist yet is only known to the code that makes it. A row that names an existing company, or another one, is refused as before (`OrgScopeTests`).
- **The seed gives the same to the companies that have no year.** `AdministrationDatabase.MigrateAndSeedAsync` (the DbMigrator) finds every company with no financial year at all and gives it the current one, in the migrator's system scope, 25 companies to a save. A company that has any year keeps what it has, a deleted one included: somebody made that year and took it away, and the seed does not bring it back. It is safe to run again and finds nothing the second time. The demonstration data (`scripts/dev/seed-demo.mjs`) builds on the year Northwind is made with and brings its earlier months to the states the demonstration shows.

## Consequences

The header has a year and a period for every company from the first day, and a person lands in the current month without choosing anything.

The default is an assumption, and it is a firm one: the year follows the calendar and is Open, and by the rules of 0017 an Open year's days cannot be changed, only a Draft year is deleted, and the years of one company may not overlap. A company whose financial year starts in another month cannot replace it. The way out is a setting of the company for the month its year starts in (the default would then follow it), which is the client's to ask for; it is listed with the open questions of the plan (section 13).

Making a company writes more: a year, twelve periods and the entries that say so (about thirty rows and as many activity entries). That is the price of never having a company without them, and is paid once.
