import { Service } from '@angular/core';
import { LifecycleApi } from '../lifecycle-api';
import type { FinancialYearCreate, FinancialYearDetail, FinancialYearSummary, FinancialYearUpdate } from './financial-year-models';

/** The financial years of the company the person is working in: the company comes from the working-context header, never from here. */
@Service()
export class FinancialYearsApi extends LifecycleApi<FinancialYearSummary, FinancialYearDetail, FinancialYearCreate, FinancialYearUpdate> {
  constructor() {
    super('financial-years');
  }
}
