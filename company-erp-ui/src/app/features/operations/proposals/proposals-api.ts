import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX, fileNameFrom } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import type { LookupOption } from '@erp/ui';
import { firstValueFrom, map, type Observable } from 'rxjs';
import type { TermsText } from '../record-parts/record-rows';
import type {
  AddProposalInput,
  FinaliseProposalInput,
  MarkProposalSentInput,
  ProposalDetail,
  ProposalFigures,
  ProposalFile,
  ProposalInput,
  ProposalRfqChoice,
  ProposalSummary,
  SendProposalInput,
} from './proposal-models';

/** How many a search answers at a time: the most the server gives. A person types more to narrow it. */
const AT_A_TIME = 50;

const named = (rfq: ProposalRfqChoice): LookupOption<number> => ({ value: rfq.id, label: rfq.number, description: [rfq.title, rfq.customerName].filter(Boolean).join(' · ') });

/** The document the customer gets, as the server made it, and the name it gave it. */
export interface ProposalDocument {
  readonly blob: Blob;
  readonly fileName: string | null;
}

/**
 * The proposals the person may see (docs/adr/0071). One is saved as a whole and goes its way by calls of its own: sent, revised, finalised, not accepted, reopened, each of which answers the whole proposal.
 * It is never switched on or off: the calls of `RecordsApi` that do that are there because the list is written against them, and nothing calls them.
 */
@Service()
export class ProposalsApi extends RecordsApi<ProposalSummary, ProposalDetail, AddProposalInput, ProposalInput> {
  constructor() {
    super('proposals', 'operations');
  }

  /** One proposal with one of its versions: the latest, or the one that is named. A deleted proposal can be read too, so that View works on a row of the Deleted filter. */
  override get(id: number, revision?: number): Observable<ProposalDetail> {
    const params = new HttpParams().set('includeDeleted', true);
    return this.http.get<ProposalDetail>(`${this.base}/${id}`, { params: revision === undefined ? params : params.set('revision', revision) });
  }

  /** What would come of this: every figure, worked out by the server. Nothing is saved. */
  preview(id: number, input: ProposalInput): Observable<ProposalFigures> {
    return this.http.post<ProposalFigures>(`${this.base}/${id}/preview`, input);
  }

  /** The document the customer gets of the latest version: with what is on screen, marked as a draft; or, once that version has gone to the customer, the very file that was sent. */
  async document(id: number, format: 'pdf' | 'xlsx', input: ProposalInput | null): Promise<ProposalDocument> {
    const response = await firstValueFrom(this.http.post(`${this.base}/${id}/document`, input, { params: { format }, responseType: 'blob', observe: 'response' }));
    return { blob: response.body ?? new Blob(), fileName: fileNameFrom(response.headers.get('Content-Disposition')) };
  }

  // --- to the customer and back -----------------------------------------------------------------------------------------------------------

  /** Saves the input and sends the latest version to the customer, from the company's own mailbox. Refused when a price has changed since the person looked (`stamp`). Asking twice sends once. */
  send(id: number, input: SendProposalInput): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/send`, input);
  }

  /** Saves the input and says that a person sends it some other way, such as through the customer's portal. */
  markSent(id: number, input: MarkProposalSentInput): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/mark-sent`, input);
  }

  /** The customer asked for a change: the next version of the price comparison, the cost sheet and the proposal, each starting as a copy of the last. */
  addRevision(id: number, version: number, changeNote: string): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/revisions`, { version, changeNote });
  }

  /** Takes the latest revision away from all three, while it has not gone to the customer. */
  removeRevision(id: number, number: number, version: number): Observable<ProposalDetail> {
    return this.http.delete<ProposalDetail>(`${this.base}/${id}/revisions/${number}`, { params: { version } });
  }

  /** The customer accepted what it was sent last. */
  finalise(id: number, input: FinaliseProposalInput): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/finalise`, input);
  }

  notAccept(id: number, version: number, reason: string): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/not-accepted`, { version, reason });
  }

  /** Opens a proposal again after the end, with the price comparison and the cost sheet it belongs to. */
  reopen(id: number, version: number, reason: string): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/reopen`, { version, reason });
  }

  // --- files -----------------------------------------------------------------------------------------------------------------------------

  /** Sends a file ahead of the call that names it. One that nothing names belongs to nobody and is thrown away by the server. */
  upload(file: File): Observable<ProposalFile> {
    const form = new FormData();
    form.append('purpose', 'document');
    form.append('file', file);
    return this.http.post<ProposalFile>(`${API_PREFIX}/operations/proposal-files`, form);
  }

  /** Puts an uploaded file in with the latest version. */
  addFile(id: number, fileId: number): Observable<ProposalDetail> {
    return this.http.post<ProposalDetail>(`${this.base}/${id}/files`, { fileIds: [fileId] });
  }

  removeFile(id: number, fileId: number): Observable<ProposalDetail> {
    return this.http.delete<ProposalDetail>(`${this.base}/${id}/files/${fileId}`);
  }

  /** Where one of the proposal's files is read from: with the person's token, so it is fetched, never linked to. */
  fileUrl(id: number, fileId: number): string {
    return `${this.base}/${id}/files/${fileId}`;
  }

  // --- what can be chosen ----------------------------------------------------------------------------------------------------------------

  /** The company's own terms and conditions that can apply to a customer, with their wording. */
  terms(): Observable<readonly TermsText[]> {
    return this.http.get<readonly TermsText[]>(`${API_PREFIX}/operations/terms-and-conditions/options`, { params: { for: 'customer' } });
  }

  /** One RFQ with the proposal it has. Null when the person may not see it, or when there is nothing to make one of. */
  rfq(id: number): Observable<ProposalRfqChoice | null> {
    return this.rfqChoices(new HttpParams().set('ids', id)).pipe(map((found) => found[0] ?? null));
  }

  /** The RFQs that can be given a proposal, as `erp-lookup` asks for them: their cost sheet is approved, and they have none yet. */
  readonly findRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.rfqChoices(this.search(term)).pipe(map((found) => found.map(named)));

  /** The RFQs that have one, to narrow the list by. */
  readonly findProposedRfqs = (term: string): Observable<readonly LookupOption<number>[]> => this.rfqChoices(this.search(term).set('proposed', true)).pipe(map((found) => found.map(named)));

  readonly rfqById = (id: number): Observable<LookupOption<number> | null> => this.rfq(id).pipe(map((rfq) => (rfq === null ? null : named(rfq))));

  private search(term: string): HttpParams {
    const params = new HttpParams().set('take', AT_A_TIME);
    const text = term.trim();
    return text === '' ? params : params.set('search', text);
  }

  private rfqChoices(params: HttpParams): Observable<readonly ProposalRfqChoice[]> {
    return this.http.get<readonly ProposalRfqChoice[]>(`${this.base}/rfq-options`, { params });
  }
}
