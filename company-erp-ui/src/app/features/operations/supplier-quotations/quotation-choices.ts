import { Service, inject } from '@angular/core';
import type { LookupOption } from '@erp/ui';
import { map, type Observable } from 'rxjs';
import { supplierLabel } from '../record-parts/supplier-name';
import type { QuotationRfqChoice, QuotationSupplierChoice } from './quotation-models';
import { QuotationsApi } from './quotations-api';

export const rfqOption = (rfq: QuotationRfqChoice): LookupOption<number> => ({ value: rfq.id, label: rfq.number, description: rfq.title ?? undefined });

/** A supplier by its ID and name, with what it has to do with the RFQ under it: the quotation it has already, or that it was asked. */
export const supplierOption = (supplier: QuotationSupplierChoice): LookupOption<number> => ({
  value: supplier.id,
  label: supplierLabel(supplier),
  description: supplier.quotationNumber !== null ? `Has quotation ${supplier.quotationNumber}` : supplier.wasAsked ? 'Was asked for this RFQ' : undefined,
});

/**
 * How the RFQs and the suppliers of quotations are searched, in the shape `erp-lookup` takes: by what is typed, and by the id a form or an address holds already. One place, for the window a
 * quotation is added in, the one its supplier is chosen in and the filters of the list.
 */
@Service()
export class QuotationChoices {
  private readonly api = inject(QuotationsApi);

  readonly findRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.api.rfqChoices({ search: term }).pipe(map((found) => found.map(rfqOption)));

  readonly rfqById = (id: number): Observable<LookupOption<number> | null> =>
    this.api.rfqChoices({ ids: [id] }).pipe(map((found) => (found.length === 0 ? null : rfqOption(found[0]))));

  /** The suppliers that go with what was typed; with an RFQ, the ones it was asked of come first. */
  findSuppliers(term: string, rfqId?: number): Observable<readonly LookupOption<number>[]> {
    return this.api.supplierChoices({ search: term }, rfqId).pipe(map((found) => found.map(supplierOption)));
  }

  readonly supplierById = (id: number): Observable<LookupOption<number> | null> =>
    this.api.supplierChoices({ ids: [id] }).pipe(map((found) => (found.length === 0 ? null : supplierOption(found[0]))));
}
