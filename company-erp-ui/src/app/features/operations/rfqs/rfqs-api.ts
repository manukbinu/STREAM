import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import { map, type Observable } from 'rxjs';
import type { DocumentTypeChoice, StoredFile } from '../record-parts/record-rows';
import type { AdditionalDocumentKind, RfqBid, RfqBidDocument, RfqBidDocumentKind, RfqBidInput, RfqPrincipal, RfqPrincipalInput } from './rfq-bid-models';
import type { EnquirySender, RfqEnquiryPlan, SaveEnquiryPlanInput } from './rfq-enquiry-models';
import type {
  CertificateChoice,
  CertificateScope,
  CustomerChoice,
  RfqTypeChoice,
  ImportOptions,
  ImportRfqInput,
  ItemChoice,
  ProductGroupChoice,
  RfqDetail,
  RfqFile,
  RfqImportDetail,
  RfqInput,
  RfqSummary,
  SupplierResolution,
  UnitChoice,
} from './rfq-models';

/** How many items a search of the lookup asks for. The server answers at most a hundred. */
const ITEMS_AT_A_TIME = 50;

/**
 * The RFQs the person may see, and the choices their form offers. An RFQ is never switched on or off: the calls of `RecordsApi` that do that
 * are there because the list is written against them, and nothing calls them.
 */
@Service()
export class RfqsApi extends RecordsApi<RfqSummary, RfqDetail, RfqInput> {
  constructor() {
    super('rfqs', 'operations');
  }

  /** A deleted RFQ can be read too, so that View works on a row of the Deleted filter; only Restore is offered on it. */
  override get(id: number): Observable<RfqDetail> {
    return this.http.get<RfqDetail>(`${this.base}/${id}`, { params: { includeDeleted: true } });
  }

  /**
   * Sends a file ahead of the RFQ's own Save, which then names it by the id this answers with. A file that no Save names belongs to nobody
   * and is thrown away by the server. Only a PDF or an Excel sheet is taken, and the server reads the bytes to say so.
   */
  upload(file: File): Observable<RfqFile> {
    const form = new FormData();
    form.append('purpose', 'document');
    form.append('file', file);
    return this.http.post<RfqFile>(`${API_PREFIX}/operations/rfq-files`, form);
  }

  /** Where one of the RFQ's saved files is read from: with the person's token, so it is fetched, never linked to. */
  fileUrl(rfqId: number, fileId: number): string {
    return `${this.base}/${rfqId}/files/${fileId}`;
  }

  // --- the bid: technical details, bidder ICV and principal documents (docs/adr/0059) -------------------------------------------------

  /**
   * Saves the technical details and the bidder ICV with their documents, in any status of an RFQ that is not deleted. All ten answers are sent (a null one clears it) with the
   * version they were read at; a change since is refused as stale. The answer is the bid as it then is.
   */
  saveBid(id: number, input: RfqBidInput): Observable<RfqBid> {
    return this.http.put<RfqBid>(`${this.base}/${id}/bid`, input);
  }

  /** The principal's ICV and documents. Only a person who may see them is answered: anybody else is refused, and the screen never asks. */
  principal(id: number): Observable<RfqPrincipal> {
    return this.http.get<RfqPrincipal>(`${this.base}/${id}/principal`);
  }

  /** Saves the principal's part, with the version it was read at, and answers it as it then is. */
  savePrincipal(id: number, input: RfqPrincipalInput): Observable<RfqPrincipal> {
    return this.http.put<RfqPrincipal>(`${this.base}/${id}/principal`, input);
  }

  /**
   * Sends a document of the bid ahead of its save, which then names it by the id this answers with: one of the eight entries of the sheet, an additional document of one of the two
   * tabs, or (`principal`) a document of the principal, which is answered without a name of its own: whatever it says here is not shown. A file that no save names is thrown away by
   * the server.
   */
  uploadBidFile(kind: RfqBidDocumentKind | AdditionalDocumentKind, file: File): Observable<RfqBidDocument>;
  uploadBidFile(kind: 'principal', file: File): Observable<StoredFile>;
  uploadBidFile(kind: RfqBidDocumentKind | AdditionalDocumentKind | 'principal', file: File): Observable<RfqBidDocument | StoredFile> {
    const form = new FormData();
    form.append('kind', kind);
    form.append('file', file);
    return this.http.post<RfqBidDocument | StoredFile>(`${API_PREFIX}/operations/rfq-bid-files`, form);
  }

  /** Where one of the bid's saved documents is read from (a download, fetched with the person's token). */
  bidDocumentUrl(rfqId: number, documentId: number): string {
    return `${this.base}/${rfqId}/bid-documents/${documentId}/file`;
  }

  /** Where one of the principal's saved documents is read from. The server names the download, since the name of the file is not kept. */
  principalDocumentUrl(rfqId: number, documentId: number): string {
    return `${this.base}/${rfqId}/principal/documents/${documentId}/file`;
  }

  /** The document types a principal's document can be of, as the customers and suppliers pick theirs. */
  documentTypes(): Observable<readonly DocumentTypeChoice[]> {
    return this.http.get<readonly DocumentTypeChoice[]>(`${API_PREFIX}/operations/document-types/options`);
  }

  /**
   * Hands the RFQ to the people who approve RFQs. What is sent is the version the person looked at: a change since is refused as stale. A refusal
   * says what is missing (`rfq.not_ready`, the problems under the field `rfq`) or that nobody has been chosen to approve (`rfq.no_approver`).
   */
  submit(id: number, version: number): Observable<RfqDetail> {
    return this.http.post<RfqDetail>(`${this.base}/${id}/submit`, { version });
  }

  /** One of the people in the role that approves RFQs accepts it. The role decides, not a permission: anybody else is refused (`rfq.not_an_approver`). */
  approve(id: number): Observable<RfqDetail> {
    return this.http.post<RfqDetail>(`${this.base}/${id}/approve`, null);
  }

  /** The same people send it back to whoever made it, saying why (at most 500 characters). */
  sendBack(id: number, reason: string): Observable<RfqDetail> {
    return this.http.post<RfqDetail>(`${this.base}/${id}/return`, { reason });
  }

  /**
   * Reads the customer's files (uploaded ahead with `upload`) into a draft RFQ made in the person's branch. The answer is how they were read; it says
   * `reading` while a slow reader is at it, and `GET` the reading by its id until it does not.
   */
  startImport(input: ImportRfqInput): Observable<RfqImportDetail> {
    return this.http.post<RfqImportDetail>(`${API_PREFIX}/operations/rfq-imports`, input);
  }

  /**
   * What the import window needs to know before it starts: whether the files of a layout the system does not know would be sent to an AI service to be read
   * (`aiReading`: it is on only where a key is configured). Asked of a person who may make an RFQ, as the import is.
   */
  importOptions(): Observable<ImportOptions> {
    return this.http.get<ImportOptions>(`${API_PREFIX}/operations/rfq-imports/options`);
  }

  /** How a reading stands now. */
  readingOf(id: number): Observable<RfqImportDetail> {
    return this.http.get<RfqImportDetail>(`${API_PREFIX}/operations/rfq-imports/${id}`);
  }

  /** The person says they have looked at what the reading asked them to look at. */
  markChecked(id: number): Observable<RfqImportDetail> {
    return this.http.post<RfqImportDetail>(`${API_PREFIX}/operations/rfq-imports/${id}/checked`, null);
  }

  /** The customers an RFQ can be made for: the active ones the person may see. */
  customers(): Observable<readonly CustomerChoice[]> {
    return this.http.get<readonly CustomerChoice[]>(`${API_PREFIX}/operations/customers/options`);
  }

  /** The RFQ types an RFQ can be of: the company's active ones. */
  rfqTypes(): Observable<readonly RfqTypeChoice[]> {
    return this.http.get<readonly RfqTypeChoice[]>(`${API_PREFIX}/operations/rfq-types/options`);
  }

  units(): Observable<readonly UnitChoice[]> {
    return this.http.get<readonly UnitChoice[]>(`${API_PREFIX}/procurement/units-of-measure/options`);
  }

  /** The main groups and sub groups a new item can be listed under. */
  productGroups(): Observable<readonly ProductGroupChoice[]> {
    return this.http.get<readonly ProductGroupChoice[]>(
      `${API_PREFIX}/procurement/product-groups/options`,
    );
  }

  /** The product certificates a line can ask for: with an item (or the group one about to be made will have), only those for that product; with neither, every active one. */
  certificates(scope: CertificateScope = {}): Observable<readonly CertificateChoice[]> {
    let params = new HttpParams();
    if (scope.itemId !== undefined) {
      params = params.set('itemId', scope.itemId);
    } else if (scope.productGroupId !== undefined) {
      params = params.set('productGroupId', scope.productGroupId);
    }
    return this.http.get<readonly CertificateChoice[]>(`${API_PREFIX}/procurement/product-certificates/options`, { params });
  }

  /** The active items that go with what was typed (an ID, a name, a part number or a customer's part number), by ID. */
  findItems(search: string, take = ITEMS_AT_A_TIME): Observable<readonly ItemChoice[]> {
    let params = new HttpParams().set('take', take);
    const text = search.trim();
    if (text !== '') {
      params = params.set('search', text);
    }
    return this.http.get<readonly ItemChoice[]>(`${API_PREFIX}/procurement/items/options`, { params });
  }

  /** The ID to propose for an item that is made with a line; null when there is none to follow yet. */
  nextItemCode(): Observable<string | null> {
    return this.http.get<{ readonly code: string | null }>(`${API_PREFIX}/procurement/items/next-code`).pipe(map((next) => next.code ?? null));
  }

  // --- the Suppliers tab: the enquiries of an approved RFQ ---------------------------------------------------------------------------

  /**
   * The Suppliers tab: the words every supplier is told, the day to reply by, each supplier (by ID) with the lines it is asked about and where its enquiry
   * stands, and the lines nobody can be asked about. Before the RFQ is approved there is nothing in it (`isOpen` is false).
   */
  enquiryPlan(rfqId: number): Observable<RfqEnquiryPlan> {
    return this.http.get<RfqEnquiryPlan>(this.enquiriesOf(rfqId));
  }

  /** Saves what the person decided, as the whole plan: a supplier that is left out is not asked (unless its enquiry has gone). Answers the plan as it then is. */
  saveEnquiryPlan(rfqId: number, input: SaveEnquiryPlanInput): Observable<RfqEnquiryPlan> {
    return this.http.put<RfqEnquiryPlan>(this.enquiriesOf(rfqId), input);
  }

  /** The mailbox every enquiry and revision leaves from, and whether anything can be sent from it now. */
  enquirySender(): Observable<EnquirySender> {
    return this.http.get<EnquirySender>(`${this.base}/enquiry-sender`);
  }

  /**
   * Sends one supplier's enquiry from the company's mailbox. Answers the plan as it then is. A refusal that is about the customer being named in the words
   * (`rfq_enquiry.needs_acknowledgement`) is sent again with `acknowledgeWarnings` once the person has read them.
   */
  sendEnquiry(rfqId: number, enquiryId: number, acknowledgeWarnings: boolean): Observable<RfqEnquiryPlan> {
    return this.http.post<RfqEnquiryPlan>(`${this.enquiriesOf(rfqId)}/${enquiryId}/send`, { acknowledgeWarnings });
  }

  /** Where one supplier's sheet is read from (`format` is `xlsx` or `pdf`): once the enquiry has been sent, it is the very file that was sent. */
  enquirySheetUrl(rfqId: number, enquiryId: number): string {
    return `${this.enquiriesOf(rfqId)}/${enquiryId}/sheet`;
  }

  private enquiriesOf(rfqId: number): string {
    return `${this.base}/${rfqId}/enquiries`;
  }

  /** Who a line with this item goes to, by supplier ID and name, and where they were found: what the line says of the manufacturer decides before the item does. */
  suppliersOfItem(itemId: number, manufacturerName: string | null = null, manufacturerNumber: string | null = null): Observable<SupplierResolution> {
    const params = { ...(manufacturerName === null ? {} : { manufacturerName }), ...(manufacturerNumber === null ? {} : { manufacturerNumber }) };
    return this.http.get<SupplierResolution>(`${this.base}/item-suppliers/${itemId}`, { params });
  }
}
