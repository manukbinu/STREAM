import { Service } from '@angular/core';
import { ProcurementApi } from '../record-parts/procurement-api';
import type { ProductCertificate, ProductCertificateInput } from './product-certificate-models';

/** The product certificates of the company the person is working in. */
@Service()
export class ProductCertificatesApi extends ProcurementApi<ProductCertificate, ProductCertificate, ProductCertificateInput> {
  constructor() {
    super('product-certificates');
  }
}
