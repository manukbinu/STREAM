import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { CompanyDetail, CompanyInput, CompanySummary } from './company-models';

@Service()
export class CompaniesApi extends RecordsApi<CompanySummary, CompanyDetail, CompanyInput> {
  constructor() {
    super('companies');
  }
}
