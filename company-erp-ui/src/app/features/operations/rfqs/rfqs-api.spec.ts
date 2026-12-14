import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import type { RfqInput } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const BASE = '/api/v1/operations/rfqs';

const INPUT: RfqInput = {
  customerId: 11,
  customerRfqNumber: '6000158172',
  rfqDate: '2026-12-01',
  title: 'Pumps for the plant',
  buyerName: 'Aisha',
  buyerEmail: 'aisha@example.test',
  currency: 'USD',
  incoterm: 'DAP',
  incotermPlace: 'Abu Dhabi',
  shipTo: 'Mussafah',
  remarks: null,
  lines: [],
  fileIds: [],
};

describe('RfqsApi', () => {
  let api: RfqsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(RfqsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  describe('the list', () => {
    it('asks for a page with the sort, the search and the two filters, under Operations', () => {
      api.list({ page: 2, pageSize: 25, sortBy: 'number', sortDirection: 'desc', search: 'pump', status: 'submitted', customerId: 11 }).subscribe();

      const request = http.expectOne((candidate) => candidate.url === BASE);
      expect(request.request.method).toBe('GET');
      expect(request.request.params.get('page')).toBe('2');
      expect(request.request.params.get('pageSize')).toBe('25');
      expect(request.request.params.get('sortBy')).toBe('number');
      expect(request.request.params.get('sortDirection')).toBe('desc');
      expect(request.request.params.get('search')).toBe('pump');
      expect(request.request.params.get('status')).toBe('submitted');
      expect(request.request.params.get('customerId')).toBe('11');
      request.flush({ items: [], page: 2, pageSize: 25, totalCount: 0, totalPages: 0, hasPrevious: false, hasNext: false });
    });

    it('leaves out what is not set, so that the server\'s own defaults apply', () => {
      api.list({ page: 1, pageSize: 25, search: '', status: '' }).subscribe();

      const request = http.expectOne((candidate) => candidate.url === BASE);
      expect(request.request.params.has('search')).toBe(false);
      expect(request.request.params.has('status')).toBe(false);
      expect(request.request.params.has('customerId')).toBe(false);
      request.flush({ items: [] });
    });
  });

  describe('one RFQ', () => {
    it('reads it, a deleted one too, so that View works on a row of the Deleted filter', () => {
      api.get(7).subscribe();

      const request = http.expectOne(`${BASE}/7?includeDeleted=true`);
      expect(request.request.method).toBe('GET');
      request.flush({});
    });

    it('adds it with the whole of what the form holds, and both lists even when they are empty', () => {
      api.create(INPUT).subscribe();

      const request = http.expectOne(BASE);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual(INPUT);
      // The lists are the whole lists: sent empty, they take everything away; left out, the server keeps what it has.
      expect(request.request.body.lines).toEqual([]);
      expect(request.request.body.fileIds).toEqual([]);
      // Its number is given by the server and is never sent.
      expect(Object.keys(request.request.body)).not.toContain('number');
      request.flush({});
    });

    it('changes it with the version it was read at, in the same body', () => {
      api
        .update(7, {
          ...INPUT,
          lines: [{ id: 3, customerLineReference: null, customerMaterialNumber: null, description: 'Pump', quantity: 2, unitId: null, requiredDate: null, specification: null, manufacturerName: null, partNumber: null, details: [] }],
          fileIds: [9],
          version: 41,
        })
        .subscribe();

      const request = http.expectOne(`${BASE}/7`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toMatchObject({ customerId: 11, version: 41, fileIds: [9] });
      expect(request.request.body.lines).toHaveLength(1);
      request.flush({});
    });

    it('deletes it, and brings it back', () => {
      api.remove(7).subscribe();
      api.restore(7).subscribe();

      expect(http.expectOne(`${BASE}/7`).request.method).toBe('DELETE');
      const restore = http.expectOne(`${BASE}/7/restore`);
      expect(restore.request.method).toBe('POST');
      expect(restore.request.body).toBeNull();
    });
  });

  describe('approval', () => {
    it('hands it over with the version that was looked at', () => {
      api.submit(7, 41).subscribe();

      const request = http.expectOne(`${BASE}/7/submit`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ version: 41 });
      request.flush({});
    });

    it('approves it with nothing but who and which', () => {
      api.approve(7).subscribe();

      const request = http.expectOne(`${BASE}/7/approve`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toBeNull();
      request.flush({});
    });

    it('sends it back with the reason', () => {
      api.sendBack(7, 'The quantity of line 2 is wrong.').subscribe();

      const request = http.expectOne(`${BASE}/7/return`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ reason: 'The quantity of line 2 is wrong.' });
      request.flush({});
    });
  });

  describe('reading the customer\'s files', () => {
    it('starts a reading with the customer and the ids of the files that were sent ahead, under Operations', () => {
      const started = vi.fn();
      api.startImport({ customerId: 12, fileIds: [11, 12] }).subscribe(started);

      const request = http.expectOne('/api/v1/operations/rfq-imports');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ customerId: 12, fileIds: [11, 12] });
      request.flush({ id: 5, status: 'reading', rfqId: null });

      expect(started).toHaveBeenCalledWith(expect.objectContaining({ id: 5, status: 'reading' }));
    });

    it('asks whether the files of a layout nobody knows would be sent to an AI service, before anything is sent', () => {
      const answer = vi.fn();
      api.importOptions().subscribe(answer);

      const request = http.expectOne('/api/v1/operations/rfq-imports/options');
      expect(request.request.method).toBe('GET');
      request.flush({ aiReading: true });
      expect(answer).toHaveBeenCalledWith({ aiReading: true });
    });

    it('asks how a reading is going by its id', () => {
      api.readingOf(5).subscribe();

      const request = http.expectOne('/api/v1/operations/rfq-imports/5');
      expect(request.request.method).toBe('GET');
      request.flush({});
    });

    it('says the person looked at what the reading asked them to look at', () => {
      api.markChecked(5).subscribe();

      const request = http.expectOne('/api/v1/operations/rfq-imports/5/checked');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toBeNull();
      request.flush({});
    });
  });

  describe('the Suppliers tab', () => {
    it('asks for the plan of an RFQ under its enquiries', () => {
      api.enquiryPlan(5).subscribe();

      const request = http.expectOne(`${BASE}/5/enquiries`);
      expect(request.request.method).toBe('GET');
      request.flush({});
    });

    it('saves the whole plan with the version it was read at, in one body', () => {
      const input = { version: 4, subject: 'Request RFQ-12', body: 'Please quote.', replyBy: '2027-01-15', suppliers: [{ supplierId: 7, lineIds: [1, 2], subject: null, body: null }] };
      api.saveEnquiryPlan(5, input).subscribe();

      const request = http.expectOne(`${BASE}/5/enquiries`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual(input);
      request.flush({});
    });

    it('sends one supplier\'s enquiry, and says whether the warnings were read', () => {
      api.sendEnquiry(5, 31, false).subscribe();
      api.sendEnquiry(5, 31, true).subscribe();

      const [first, second] = http.match(`${BASE}/5/enquiries/31/send`);
      expect(first.request.method).toBe('POST');
      expect(first.request.body).toEqual({ acknowledgeWarnings: false });
      expect(second.request.body).toEqual({ acknowledgeWarnings: true });
      first.flush({});
      second.flush({});
    });

    it('says where one supplier\'s sheet is read from', () => {
      expect(api.enquirySheetUrl(5, 31)).toBe(`${BASE}/5/enquiries/31/sheet`);
    });
  });

  describe('its files', () => {
    it('sends a file ahead of the RFQ as a multipart form, with the file and what it is for', () => {
      const file = new File(['%PDF-1.7'], 'enquiry.pdf', { type: 'application/pdf' });
      const stored = vi.fn();
      api.upload(file).subscribe(stored);

      const request = http.expectOne('/api/v1/operations/rfq-files');
      expect(request.request.method).toBe('POST');
      const body = request.request.body as FormData;
      expect(body).toBeInstanceOf(FormData);
      expect(body.get('file')).toBe(file);
      expect(body.get('purpose')).toBe('document');
      request.flush({ id: 9, fileName: 'enquiry.pdf', contentType: 'application/pdf', size: 8 });

      expect(stored).toHaveBeenCalledWith({ id: 9, fileName: 'enquiry.pdf', contentType: 'application/pdf', size: 8 });
    });

    it('says where a saved file is read from: through its RFQ, which the person\'s token is sent to', () => {
      expect(api.fileUrl(7, 9)).toBe('/api/v1/operations/rfqs/7/files/9');
    });
  });

  describe('what the form chooses from', () => {
    it('asks the customers where Operations keeps them, and the rest where Procurement keeps them', () => {
      api.customers().subscribe();
      api.units().subscribe();
      api.productGroups().subscribe();
      api.manufacturers().subscribe();

      for (const url of [
        '/api/v1/operations/customers/options',
        '/api/v1/procurement/units-of-measure/options',
        '/api/v1/procurement/product-groups/options',
        '/api/v1/procurement/manufacturers/options',
      ]) {
        const request = http.expectOne(url);
        expect(request.request.method).toBe('GET');
        request.flush([]);
      }
    });

    it('searches the items by what was typed, and asks for at most fifty unless it says otherwise', () => {
      const found = vi.fn();
      api.findItems('  bolt ').subscribe(found);
      api.findItems('nut', 20).subscribe();

      const first = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items/options' && candidate.params.get('search') === 'bolt');
      expect(first.request.params.get('take')).toBe('50');
      first.flush([{ id: 4, code: 'SED-I004', name: 'Hex bolt', unitId: 2, unitCode: 'PCS' }]);
      const second = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items/options' && candidate.params.get('search') === 'nut');
      expect(second.request.params.get('take')).toBe('20');
      second.flush([]);

      expect(found).toHaveBeenCalledWith([{ id: 4, code: 'SED-I004', name: 'Hex bolt', unitId: 2, unitCode: 'PCS' }]);
    });

    it('asks for the first items there are when nothing was typed', () => {
      api.findItems('').subscribe();

      const request = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items/options');
      expect(request.request.params.has('search')).toBe(false);
      expect(request.request.params.get('take')).toBe('50');
      request.flush([]);
    });

    it('asks for the ID to propose for an item that is made with a line, and says nothing when there is none to follow yet', () => {
      const codes: (string | null)[] = [];
      api.nextItemCode().subscribe((code) => codes.push(code));
      http.expectOne('/api/v1/procurement/items/next-code').flush({ code: 'SED-I002' });
      api.nextItemCode().subscribe((code) => codes.push(code));
      http.expectOne('/api/v1/procurement/items/next-code').flush({ code: null });

      expect(codes).toEqual(['SED-I002', null]);
    });

    it('asks who an enquiry for an item goes to, by supplier ID', () => {
      const answer = vi.fn();
      api.suppliersOfItem(4).subscribe(answer);

      http.expectOne('/api/v1/procurement/items/4/suppliers').flush({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003' }] });

      expect(answer).toHaveBeenCalledWith({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003' }] });
    });
  });
});
