import { Service } from '@angular/core';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { UnitOfMeasure, UnitOfMeasureInput } from './unit-of-measure-models';

/** The units of measure of the company the person is working in. */
@Service()
export class UnitsOfMeasureApi extends ProcurementApi<UnitOfMeasure, UnitOfMeasure, UnitOfMeasureInput> {
  constructor() {
    super('units-of-measure');
  }
}
