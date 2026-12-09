import type { FinancialPeriodSummary } from '../financial-periods/financial-period-models';
import type { LifecycleStatus } from '../lifecycle';

/** How the periods of a new year are made: one for each month, one for each quarter, or none (they are added by hand). */
export type PeriodPattern = 'monthly' | 'quarterly' | 'none';

/**
 * A financial year as a list shows it (`GET /api/v1/administration/financial-years`): the stretch of time a company keeps its books for, from
 * its first day to its last. The dates are calendar days (`yyyy-MM-dd`); the times are ISO, in UTC.
 */
export interface FinancialYearSummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly status: LifecycleStatus;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly periodCount: number;
  /** When it last moved along its life cycle, and who moved it: nothing while it is still a Draft. */
  readonly statusChangedAt: string | null;
  readonly statusChangedByName: string | null;
  /** The row version: sent back with an update so that a change made in the meantime is noticed, not overwritten. */
  readonly version: number;
}

export interface FinancialYearDetail extends FinancialYearSummary {
  readonly periods: readonly FinancialPeriodSummary[];
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

/** What is sent to add a year: the periods it is made of are generated from `periodPattern`. */
export interface FinancialYearCreate {
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly isActive: boolean;
  readonly periodPattern: PeriodPattern;
}

/** What is sent to change a year. An update also carries the `version` of the record it was made from. */
export interface FinancialYearUpdate {
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly isActive: boolean;
}
