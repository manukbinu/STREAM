import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { LookupOption } from '@erp/ui';
import { comparisonRfq } from '../../../../testing/comparison';
import { ComparisonsApi } from './comparisons-api';

const BASE = '/api/v1/operations/price-comparisons';

describe('ComparisonsApi', () => {
  let api: ComparisonsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ComparisonsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const input = { currency: 'USD', rates: [{ currency: 'EUR', rate: null }], remarks: null, lines: [] };

  it('reads a comparison, a deleted one too', () => {
    api.get(5).subscribe();

    http.expectOne(`${BASE}/5?includeDeleted=true`).flush({});
  });

  it('is made for an RFQ', () => {
    api.create({ rfqId: 7 }).subscribe();

    const { request } = http.expectOne(BASE);
    expect([request.method, request.body]).toEqual(['POST', { rfqId: 7 }]);
  });

  it('has what a person is deciding worked out, saved and completed: the same input for all three', () => {
    api.preview(5, input).subscribe();
    api.update(5, { ...input, version: 31 }).subscribe();
    api.complete(5, { ...input, version: 31, stamp: 'stamp-1', acknowledged: true }).subscribe();

    const preview = http.expectOne(`${BASE}/5/preview`).request;
    expect([preview.method, preview.body]).toEqual(['POST', input]);
    const save = http.expectOne(`${BASE}/5`).request;
    expect([save.method, save.body]).toEqual(['PUT', { ...input, version: 31 }]);
    const complete = http.expectOne(`${BASE}/5/complete`).request;
    expect([complete.method, complete.body]).toEqual(['POST', { ...input, version: 31, stamp: 'stamp-1', acknowledged: true }]);
  });

  it('takes a completed one back', () => {
    api.changeAgain(5).subscribe();

    expect(http.expectOne(`${BASE}/5/change-again`).request.method).toBe('POST');
  });

  it('searches the RFQs that can be compared, at most fifty at a time, and says how many suppliers have given prices', () => {
    const found: (readonly LookupOption<number>[])[] = [];
    api.findRfqs(' gaskets ').subscribe((options) => found.push(options));
    api.findRfqs('').subscribe((options) => found.push(options));

    http.expectOne(`${BASE}/rfq-options?take=50&search=gaskets`).flush([comparisonRfq(7), comparisonRfq(8, { title: null, suppliersWithPrices: 1 })]);
    http.expectOne(`${BASE}/rfq-options?take=50`).flush([]);

    expect(found).toEqual([
      [
        { value: 7, label: 'RFQ-26-00007', description: 'Gaskets, valves and bolts · Example Gas Operations · 3 suppliers with prices' },
        { value: 8, label: 'RFQ-26-00008', description: 'Example Gas Operations · 1 supplier with prices' },
      ],
      [],
    ]);
  });

  it('searches the RFQs that have one, to narrow the list by, and names one by its id', () => {
    let found: readonly LookupOption<number>[] = [];
    let named: LookupOption<number> | null | undefined;
    let nobody: LookupOption<number> | null | undefined;
    api.findComparedRfqs('RFQ-26').subscribe((options) => (found = options));
    api.rfqById(7).subscribe((option) => (named = option));
    api.rfqById(99).subscribe((option) => (nobody = option));

    http.expectOne(`${BASE}/rfq-options?take=50&search=RFQ-26&compared=true`).flush([comparisonRfq(7)]);
    http.expectOne(`${BASE}/rfq-options?ids=7`).flush([comparisonRfq(7, { title: null })]);
    http.expectOne(`${BASE}/rfq-options?ids=99`).flush([]);

    expect(found).toEqual([{ value: 7, label: 'RFQ-26-00007', description: 'Gaskets, valves and bolts' }]);
    expect(named).toEqual({ value: 7, label: 'RFQ-26-00007', description: 'Example Gas Operations' });
    expect(nobody).toBeNull();
  });
});
