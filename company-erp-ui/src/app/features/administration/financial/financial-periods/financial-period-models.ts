import type { LifecycleStatus } from '../lifecycle';

/**
 * A financial period as a list shows it (`GET /api/v1/administration/financial-periods`): one stretch of a financial year, a month or a quarter
 * or whatever the year was divided into. The dates are calendar days (`yyyy-MM-dd`); the times are ISO, in UTC.
 */
export interface FinancialPeriodSummary {
  readonly id: number;
  readonly financialYearId: number;
  /** The code of its year, so that a list of the periods of several years says which is which. */
  readonly yearCode: string;
  /** Its place in its year, from 1. */
  readonly sequenceNumber: number;
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly status: LifecycleStatus;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  /** When it last moved along its life cycle, and who moved it: nothing while it is still a Draft. */
  readonly statusChangedAt: string | null;
  readonly statusChangedByName: string | null;
  /** The row version: sent back with an update so that a change made in the meantime is noticed, not overwritten. */
  readonly version: number;
}

export interface FinancialPeriodDetail extends FinancialPeriodSummary {
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

/** What is sent to add a period to a year. */
export interface FinancialPeriodCreate {
  readonly financialYearId: number;
  readonly sequenceNumber: number;
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly isActive: boolean;
}

/** What is sent to change a period (its year does not change). An update also carries the `version` of the record it was made from. */
export interface FinancialPeriodUpdate {
  readonly sequenceNumber: number;
  readonly code: string;
  readonly name: string;
  readonly startDate: string;
  readonly endDate: string;
  readonly isActive: boolean;
}
