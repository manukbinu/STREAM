# 0017. Financial years and periods: one calendar per company, one life cycle

Status: Accepted (2026-12-09). Built in Stage 5B. The full design is in [`implementation-plan-financial-context.md`](../implementation-plan-financial-context.md), §4.2; the business rules are in its §7.

## Context

The client requires financial years and periods as foundational concepts, managed under Administration → Basic. Different companies may have different years. Periods are monthly by default,
must not overlap within a company and year, and have the statuses Draft, Open, Closed and Locked, with reopening subject to authorization. Every opening, closing, locking and reopening must
appear in the activity log.

## Decision

- **A year belongs to one company** (`financial_years.company_id`); the same calendar for another company is another row. Status is per company by nature. A period's key
  `(financial_year_id, company_id)` makes a period in another company's year impossible.
- **Calendar dates.** Start and end are PostgreSQL `date` values, compared directly with a transaction's date, with no time-zone arithmetic. "Today", used to propose a period, is the company's local date,
  so Company gets a time zone.
- **No overlaps, enforced by the database.** A company's live years do not overlap, nor do its live periods. An exclusion constraint (`btree_gist`) backs the handler's check, so two
  saves at the same moment cannot both succeed. A period lies inside its year.
- **One life cycle for years and periods.** Draft → Open → Closed → Locked; Closed → Open and Locked → Open by reopening, with a required reason. Only Open accepts transactions. Each transition
  is a permission of its own (`open`, `close`, `lock`, `reopen`, `reopen-locked`), so reopening a locked year or period can be given to fewer people than reopening a closed one. Every field
  can be edited in Draft, only the name once opened; delete and restore exist only in Draft.
- **Rules between years and periods.** A year opens only when its periods cover it without a gap. A period opens only in an Open year. A year closes only when all its periods are Closed or
  Locked. Locking a year locks its periods. Reopening a year reopens no period.
- **Generated periods.** Creating a year generates monthly periods by default (quarterly, or none, on request), numbered in sequence and editable until the year opens.
- **The entity logs its own transitions.** `Open()`, `Close()`, `Lock()` and `Reopen()` raise named activities (`OpenFinancialPeriod`, `CloseFinancialYear`, ...) with the old and new status and the
  reason, written in the same save. The status columns stay out of the generic update event, so one action makes one entry.
- **Menu.** Administration → Basic → Financial Management → Financial Year and Financial Period. Both screens use the shared record modal ([0015](0015-modal-first-record-forms.md)).

## Consequences

Closing entries, opening balances, adjustment periods and posting into a closed period belong to the Finance module. Period status is company-wide; a status per branch would be a later,
additive change. Rules R1 to R16 of the plan are working assumptions the client can still change before Stage 5B.
