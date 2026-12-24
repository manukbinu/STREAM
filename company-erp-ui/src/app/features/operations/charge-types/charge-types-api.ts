import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { Observable } from 'rxjs';
import type { ChargeType, ChargeTypeChoice, ChargeTypeInput } from './charge-type-models';

/** The charge types of the company the person is working in. */
@Service()
export class ChargeTypesApi extends RecordsApi<ChargeType, ChargeType, ChargeTypeInput> {
  constructor() {
    super('charge-types', 'operations');
  }

  /** The ones a charge can be given, by name. Whoever fills in a cost sheet needs them, whatever they may do with the list. */
  choices(): Observable<readonly ChargeTypeChoice[]> {
    return this.http.get<readonly ChargeTypeChoice[]>(`${this.base}/options`);
  }
}
