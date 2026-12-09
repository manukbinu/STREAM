import { Service } from '@angular/core';
import { LifecycleApi } from '../lifecycle-api';
import type { FinancialPeriodCreate, FinancialPeriodDetail, FinancialPeriodSummary, FinancialPeriodUpdate } from './financial-period-models';

/** The financial periods of the company the person is working in: the company comes from the working-context header, never from here. */
@Service()
export class FinancialPeriodsApi extends LifecycleApi<FinancialPeriodSummary, FinancialPeriodDetail, FinancialPeriodCreate, FinancialPeriodUpdate> {
  constructor() {
    super('financial-periods');
  }
}
