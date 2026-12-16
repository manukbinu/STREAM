import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { RfqType, RfqTypeInput } from './rfq-type-models';

/** The RFQ types of the company the person is working in. */
@Service()
export class RfqTypesApi extends RecordsApi<RfqType, RfqType, RfqTypeInput> {
  constructor() {
    super('rfq-types', 'operations');
  }
}
