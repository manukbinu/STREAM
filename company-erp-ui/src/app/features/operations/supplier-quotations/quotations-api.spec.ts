import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { QuotationsApi } from './quotations-api';

const BASE = '/api/v1/operations/supplier-quotations';

describe('QuotationsApi', () => {
  let api: QuotationsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(QuotationsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads a quotation, a deleted one too', () => {
    api.get(5).subscribe();

    http.expectOne(`${BASE}/5?includeDeleted=true`).flush({});
  });

  it('saves the answers of one version', () => {
    const input = { versionNumber: 1, rowVersion: 51, supplierReference: 'Q-1', validUntil: null, remarks: null, lines: null, fileIds: null };
    api.saveAnswers(5, input).subscribe();

    const { request } = http.expectOne(`${BASE}/5`);
    expect(request.method).toBe('PUT');
    expect(request.body).toEqual(input);
  });

  it('marks one as checked, and says which supplier one is from', () => {
    api.check(5).subscribe();
    api.chooseSupplier(5, 3, true).subscribe();

    expect(http.expectOne(`${BASE}/5/check`).request.method).toBe('POST');
    const { request } = http.expectOne(`${BASE}/5/supplier`);
    expect(request.method).toBe('PUT');
    expect(request.body).toEqual({ supplierId: 3, merge: true });
  });

  it('searches the RFQs and the suppliers, at most fifty at a time, and names the ones that are chosen by their ids', () => {
    api.rfqChoices({ search: ' pumps ' }).subscribe();
    api.rfqChoices({ ids: [7] }).subscribe();
    api.supplierChoices({ search: '' }, 7).subscribe();
    api.supplierChoices({ search: 'exa' }).subscribe();

    http.expectOne(`${BASE}/rfq-options?take=50&search=pumps`).flush([]);
    http.expectOne(`${BASE}/rfq-options?ids=7`).flush([]);
    http.expectOne(`${BASE}/supplier-options?take=50&rfqId=7`).flush([]);
    http.expectOne(`${BASE}/supplier-options?take=50&search=exa`).flush([]);
  });

  it('asks what a supplier was asked for an RFQ', () => {
    api.draft(7, 3).subscribe();

    http.expectOne(`${BASE}/draft?rfqId=7&supplierId=3`).flush({});
  });

  it('sends a file ahead of the quotation, and says where one is read from', () => {
    api.upload(new File(['x'], 'offer.pdf')).subscribe();

    const { request } = http.expectOne('/api/v1/operations/supplier-quotation-files');
    const body = request.body as FormData;
    expect(body.get('purpose')).toBe('document');
    expect((body.get('file') as File).name).toBe('offer.pdf');
    expect(api.fileUrl(5, 12)).toBe(`${BASE}/5/files/12`);
  });

  it('has the prices of a sheet put in, or kept as a revision', () => {
    api.usePrices(5, 12, { asNewRevision: true, rowVersion: 51 }).subscribe();

    const { request } = http.expectOne(`${BASE}/5/files/12/prices`);
    expect(request.method).toBe('POST');
    expect(request.body).toEqual({ asNewRevision: true, rowVersion: 51 });
  });

  it('makes a revision, sends one, takes one away, and says where a sheet is read from', () => {
    const input = { after: 0, send: true, subject: 's', body: 'b', replyBy: null, currency: null, deliveryTerms: null, lines: [], alsoSupplierIds: [8], acknowledgeWarnings: false };
    api.revisionDraft(5).subscribe();
    api.addRevision(5, input).subscribe();
    api.sendRevision(5, 1, true).subscribe();
    api.removeRevision(5, 1).subscribe();

    expect(http.expectOne(`${BASE}/5/revision-draft`).request.method).toBe('GET');
    expect(http.expectOne(`${BASE}/5/revisions`).request.body).toEqual(input);
    expect(http.expectOne(`${BASE}/5/revisions/1/send`).request.body).toEqual({ acknowledgeWarnings: true });
    expect(http.expectOne(`${BASE}/5/revisions/1`).request.method).toBe('DELETE');
    expect(api.sheetUrl(5, 0)).toBe(`${BASE}/5/revisions/0/sheet`);
  });
});
