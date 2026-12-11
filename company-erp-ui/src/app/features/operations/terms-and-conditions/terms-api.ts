import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { Terms, TermsInput } from './terms-models';

/** The terms and conditions of the company the person is working in. */
@Service()
export class TermsApi extends RecordsApi<Terms, Terms, TermsInput> {
  constructor() {
    super('terms-and-conditions', 'operations');
  }
}
