import { Service } from '@angular/core';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { Manufacturer, ManufacturerInput } from './manufacturer-models';

/** The manufacturers of the company the person is working in. */
@Service()
export class ManufacturersApi extends ProcurementApi<Manufacturer, Manufacturer, ManufacturerInput> {
  constructor() {
    super('manufacturers');
  }
}
