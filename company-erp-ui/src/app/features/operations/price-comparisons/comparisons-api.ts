import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { LookupOption } from '@erp/ui';
import { map, type Observable } from 'rxjs';
import type {
  AddComparisonInput,
  CompleteComparisonInput,
  ComparisonDetail,
  ComparisonFigures,
  ComparisonInput,
  ComparisonRfqChoice,
  ComparisonSummary,
  SaveComparisonInput,
} from './comparison-models';

/** How many a search answers at a time: the most the server gives. A person types more to narrow it. */
const AT_A_TIME = 50;

const compared = (rfq: ComparisonRfqChoice): LookupOption<number> => ({ value: rfq.id, label: rfq.number, description: rfq.title ?? rfq.customerName });

const open = (rfq: ComparisonRfqChoice): LookupOption<number> => ({
  value: rfq.id,
  label: rfq.number,
  description: [rfq.title, rfq.customerName, rfq.suppliersWithPrices === 1 ? '1 supplier with prices' : `${rfq.suppliersWithPrices} suppliers with prices`].filter(Boolean).join(' · '),
});

/**
 * The price comparisons the person may see (docs/adr/0069). One is saved, completed and taken back as a whole, and is never switched on or off: the calls of `RecordsApi` that do that are there
 * because the list is written against them, and nothing calls them.
 */
@Service()
export class ComparisonsApi extends RecordsApi<ComparisonSummary, ComparisonDetail, AddComparisonInput, Omit<SaveComparisonInput, 'version'>> {
  constructor() {
    super('price-comparisons', 'operations');
  }

  /** The latest version, or an earlier one to look at. A deleted comparison can be read too, so that View works on a row of the Deleted filter; only Restore is offered on it. */
  override get(id: number, revision?: number): Observable<ComparisonDetail> {
    return this.http.get<ComparisonDetail>(`${this.base}/${id}`, { params: { includeDeleted: true, ...(revision === undefined ? {} : { revision }) } });
  }

  /** What would come of this: every figure, worked out by the server. Nothing is saved. */
  preview(id: number, input: ComparisonInput): Observable<ComparisonFigures> {
    return this.http.post<ComparisonFigures>(`${this.base}/${id}/preview`, input);
  }

  /** Saves what the person has decided and completes the comparison with it. Refused when a price has changed since they looked (`stamp`), or when something is still to be decided. */
  complete(id: number, input: CompleteComparisonInput): Observable<ComparisonDetail> {
    return this.http.post<ComparisonDetail>(`${this.base}/${id}/complete`, input);
  }

  /** Makes a completed comparison a draft again, with everything that was decided. */
  changeAgain(id: number): Observable<ComparisonDetail> {
    return this.http.post<ComparisonDetail>(`${this.base}/${id}/change-again`, null);
  }

  // --- the RFQs -------------------------------------------------------------------------------------------------------------------------

  /** One RFQ, with how many suppliers have given prices for it and the comparison it has. Null when the person may not see it. */
  rfq(id: number): Observable<ComparisonRfqChoice | null> {
    return this.rfqChoices(new HttpParams().set('ids', id)).pipe(map((found) => found[0] ?? null));
  }

  /** The RFQs that can be given a comparison, as `erp-lookup` asks for them: approved or sent, at least one supplier has given a price, and they have none yet. */
  readonly findRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.rfqChoices(this.search(term)).pipe(map((found) => found.map(open)));

  /** The RFQs that have one, to narrow the list by. */
  readonly findComparedRfqs = (term: string): Observable<readonly LookupOption<number>[]> =>
    this.rfqChoices(this.search(term).set('compared', true)).pipe(map((found) => found.map(compared)));

  readonly rfqById = (id: number): Observable<LookupOption<number> | null> => this.rfq(id).pipe(map((rfq) => (rfq === null ? null : compared(rfq))));

  private search(term: string): HttpParams {
    const params = new HttpParams().set('take', AT_A_TIME);
    const text = term.trim();
    return text === '' ? params : params.set('search', text);
  }

  private rfqChoices(params: HttpParams): Observable<readonly ComparisonRfqChoice[]> {
    return this.http.get<readonly ComparisonRfqChoice[]>(`${this.base}/rfq-options`, { params });
  }
}
