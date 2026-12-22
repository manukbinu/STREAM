import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import type { Observable } from 'rxjs';
import type {
  AddQuotationInput,
  AddRevisionInput,
  MadeRevisions,
  QuotationDetail,
  QuotationDraft,
  QuotationFile,
  QuotationRfqChoice,
  QuotationSummary,
  QuotationSupplierChoice,
  RemovedRevision,
  RevisionDraft,
  SaveQuotationInput,
  UsePricesInput,
} from './quotation-models';

/** How many a search answers at a time: the most the server gives. A person types more to narrow it. */
const AT_A_TIME = 50;

/** What a list of choices is asked for: the ones that go with what was typed, or the ones with these ids (to name what is already chosen). */
export interface ChoiceQuery {
  readonly search?: string;
  readonly ids?: readonly number[];
}

function choiceParams({ search, ids }: ChoiceQuery): HttpParams {
  if (ids !== undefined) {
    return new HttpParams().set('ids', ids.join(','));
  }

  const params = new HttpParams().set('take', AT_A_TIME);
  const text = search?.trim() ?? '';
  return text === '' ? params : params.set('search', text);
}

/**
 * The suppliers' quotations the person may see, their versions, mails and files (docs/adr/0067). A quotation is never switched on or off, and its answers are saved a version at a time
 * (`saveAnswers`): the calls of `RecordsApi` that do otherwise are there because the list is written against them, and nothing calls them.
 */
@Service()
export class QuotationsApi extends RecordsApi<QuotationSummary, QuotationDetail, AddQuotationInput> {
  constructor() {
    super('supplier-quotations', 'operations');
  }

  /** A deleted quotation can be read too, so that View works on a row of the Deleted filter; only Restore is offered on it. */
  override get(id: number): Observable<QuotationDetail> {
    return this.http.get<QuotationDetail>(`${this.base}/${id}`, { params: { includeDeleted: true } });
  }

  /** Changes what the supplier answered in one version. A change since it was read is refused as stale. */
  saveAnswers(id: number, input: SaveQuotationInput): Observable<QuotationDetail> {
    return this.http.put<QuotationDetail>(`${this.base}/${id}`, input);
  }

  /** Says that somebody has looked at what came in. */
  check(id: number): Observable<QuotationDetail> {
    return this.http.post<QuotationDetail>(`${this.base}/${id}/check`, null);
  }

  /**
   * Says which supplier a quotation is from that came by mail and could not be told. A supplier that has one for the RFQ already is refused (`supplier_quotation.supplier_has_one`) unless
   * `merge` says that the mails move there; the answer is then that other quotation.
   */
  chooseSupplier(id: number, supplierId: number, merge: boolean): Observable<QuotationDetail> {
    return this.http.put<QuotationDetail>(`${this.base}/${id}/supplier`, { supplierId, merge });
  }

  // --- what can be chosen when one is added by hand ------------------------------------------------------------------------------------

  /** The RFQs a quotation can be put in for: the approved and the sent ones. */
  rfqChoices(query: ChoiceQuery): Observable<readonly QuotationRfqChoice[]> {
    return this.http.get<readonly QuotationRfqChoice[]>(`${this.base}/rfq-options`, { params: choiceParams(query) });
  }

  /** The suppliers a quotation can be from, by ID and name: the ones that were asked for the RFQ first. */
  supplierChoices(query: ChoiceQuery, rfqId?: number): Observable<readonly QuotationSupplierChoice[]> {
    const params = choiceParams(query);
    return this.http.get<readonly QuotationSupplierChoice[]>(`${this.base}/supplier-options`, { params: rfqId === undefined ? params : params.set('rfqId', rfqId) });
  }

  /** What the form for a new quotation starts from: what this supplier was asked for this RFQ. */
  draft(rfqId: number, supplierId: number): Observable<QuotationDraft> {
    return this.http.get<QuotationDraft>(`${this.base}/draft`, { params: { rfqId, supplierId } });
  }

  // --- files -----------------------------------------------------------------------------------------------------------------------------

  /** Sends a file ahead of the save that names it. One that no save names belongs to nobody and is thrown away by the server. */
  upload(file: File): Observable<QuotationFile> {
    const form = new FormData();
    form.append('purpose', 'document');
    form.append('file', file);
    return this.http.post<QuotationFile>(`${API_PREFIX}/operations/supplier-quotation-files`, form);
  }

  /** Where one of the quotation's files is read from: with the person's token, so it is fetched, never linked to. */
  fileUrl(id: number, fileId: number): string {
    return `${this.base}/${id}/files/${fileId}`;
  }

  /** Has the prices of a sheet that came by mail put in: over what the version it answers holds, or as a revision of their own. Refused when that version is not the one the person was shown (`rowVersion`). */
  usePrices(id: number, fileId: number, input: UsePricesInput): Observable<QuotationDetail> {
    return this.http.post<QuotationDetail>(`${this.base}/${id}/files/${fileId}/prices`, input);
  }

  // --- revisions -------------------------------------------------------------------------------------------------------------------------

  /** What the window for a new revision starts from. Refused, with why, when there can be none now. */
  revisionDraft(id: number): Observable<RevisionDraft> {
    return this.http.get<RevisionDraft>(`${this.base}/${id}/revision-draft`);
  }

  /**
   * Makes the next revision, and the same one for each other supplier that is named. Nothing is sent by it: each that is to be sent goes with a request of its own (`sendRevision`), so that
   * what the mail service says about one supplier is told apart from the rest.
   */
  addRevision(id: number, input: AddRevisionInput): Observable<MadeRevisions> {
    return this.http.post<MadeRevisions>(`${this.base}/${id}/revisions`, input);
  }

  /** Sends one revision to its supplier, from the company's own mailbox. */
  sendRevision(id: number, number: number, acknowledgeWarnings: boolean): Observable<QuotationDetail> {
    return this.http.post<QuotationDetail>(`${this.base}/${id}/revisions/${number}/send`, { acknowledgeWarnings });
  }

  /** Takes the latest revision away, while it has not been sent and nothing has come back for it. */
  removeRevision(id: number, number: number): Observable<RemovedRevision> {
    return this.http.delete<RemovedRevision>(`${this.base}/${id}/revisions/${number}`);
  }

  /** Where the sheet of one version is read from (`format` is `xlsx` or `pdf`): once it has been sent, it is the very file that was sent. */
  sheetUrl(id: number, number: number): string {
    return `${this.base}/${id}/revisions/${number}/sheet`;
  }
}
