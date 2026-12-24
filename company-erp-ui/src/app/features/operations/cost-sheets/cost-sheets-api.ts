import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { LookupOption } from '@erp/ui';
import { map, type Observable } from 'rxjs';
import type {
  AddCostSheetInput,
  CostFigures,
  CostSheetDetail,
  CostSheetInput,
  CostSheetRfqChoice,
  CostSheetSummary,
  SaveCostSheetInput,
  SubmitCostSheetInput,
} from './cost-sheet-models';

/** How many a search answers at a time: the most the server gives. A person types more to narrow it. */
const AT_A_TIME = 50;

const named = (rfq: CostSheetRfqChoice): LookupOption<number> => ({ value: rfq.id, label: rfq.number, description: [rfq.title, rfq.customerName].filter(Boolean).join(' · ') });

/**
 * The cost sheets the person may see (docs/adr/0070). One is saved, submitted, approved, returned and taken back as a whole, and is never switched on or off: the calls of `RecordsApi` that do that
 * are there because the list is written against them, and nothing calls them.
 */
@Service()
export class CostSheetsApi extends RecordsApi<CostSheetSummary, CostSheetDetail, AddCostSheetInput, Omit<SaveCostSheetInput, 'version'>> {
  constructor() {
    super('cost-sheets', 'operations');
  }

  /** The latest version, or an earlier one to look at. A deleted cost sheet can be read too, so that View works on a row of the Deleted filter; only Restore is offered on it. */
  override get(id: number, revision?: number): Observable<CostSheetDetail> {
    return this.http.get<CostSheetDetail>(`${this.base}/${id}`, { params: { includeDeleted: true, ...(revision === undefined ? {} : { revision }) } });
  }

  /** What would come of this: every figure, worked out by the server. Nothing is saved. */
  preview(id: number, input: CostSheetInput): Observable<CostFigures> {
    return this.http.post<CostFigures>(`${this.base}/${id}/preview`, input);
  }

  /** Saves what the person has entered and hands the sheet to the people who approve it. Refused when a cost has changed since they looked (`stamp`), or when something is still missing. */
  submit(id: number, input: SubmitCostSheetInput): Observable<CostSheetDetail> {
    return this.http.post<CostSheetDetail>(`${this.base}/${id}/submit`, input);
  }

  /** `version` says which figures the person has looked at: a sheet that was taken back and submitted again meanwhile is another one. */
  approve(id: number, version: number): Observable<CostSheetDetail> {
    return this.http.post<CostSheetDetail>(`${this.base}/${id}/approve`, { version });
  }

  sendBack(id: number, version: number, reason: string): Observable<CostSheetDetail> {
    return this.http.post<CostSheetDetail>(`${this.base}/${id}/return`, { version, reason });
  }

  /** Makes a submitted or approved sheet a draft again, with everything that was entered. */
  changeAgain(id: number, version: number): Observable<CostSheetDetail> {
    return this.http.post<CostSheetDetail>(`${this.base}/${id}/change-again`, { version });
  }

  // --- the RFQs -------------------------------------------------------------------------------------------------------------------------

  /** One RFQ whose prices have been compared, with the cost sheet it has. Null when the person may not see it, or when there is nothing to make one of. */
  rfq(id: number): Observable<CostSheetRfqChoice | null> {
    return this.rfqChoices(new HttpParams().set('ids', id)).pipe(map((found) => found[0] ?? null));
  }

  /** The RFQs that can be given a cost sheet, as `erp-lookup` asks for them: their price comparison is completed, and they have none yet. */
  readonly findRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.rfqChoices(this.search(term)).pipe(map((found) => found.map(named)));

  /** The RFQs that have one, to narrow the list by. */
  readonly findCostedRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.rfqChoices(this.search(term).set('costed', true)).pipe(map((found) => found.map(named)));

  readonly rfqById = (id: number): Observable<LookupOption<number> | null> => this.rfq(id).pipe(map((rfq) => (rfq === null ? null : named(rfq))));

  private search(term: string): HttpParams {
    const params = new HttpParams().set('take', AT_A_TIME);
    const text = term.trim();
    return text === '' ? params : params.set('search', text);
  }

  private rfqChoices(params: HttpParams): Observable<readonly CostSheetRfqChoice[]> {
    return this.http.get<readonly CostSheetRfqChoice[]>(`${this.base}/rfq-options`, { params });
  }
}
