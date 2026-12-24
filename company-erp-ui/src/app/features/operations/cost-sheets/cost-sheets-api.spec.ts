import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { LookupOption } from '@erp/ui';
import { SHIPPING, costSheetRfq } from '../../../../testing/cost-sheet';
import type { CostSheetInput } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

const BASE = '/api/v1/operations/cost-sheets';

describe('CostSheetsApi', () => {
  let api: CostSheetsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(CostSheetsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const input: CostSheetInput = {
    profitPercent: 10,
    charges: [{ chargeTypeId: SHIPPING.id, description: null, basis: 'amount', value: 243, currency: 'USD' }],
    items: [{ key: 'rfq-102', profitPercent: 12.5, charges: [] }],
    rates: [{ currency: 'EUR', rate: null }],
    remarks: null,
  };
  const sentTo = (url: string) => {
    const { request } = http.expectOne(url);
    return [request.method, request.body];
  };

  it('reads a cost sheet, a deleted one too', () => {
    api.get(9).subscribe();

    http.expectOne(`${BASE}/9?includeDeleted=true`).flush({});
  });

  it('is made for an RFQ', () => {
    api.create({ rfqId: 7 }).subscribe();

    expect(sentTo(BASE)).toEqual(['POST', { rfqId: 7 }]);
  });

  it('has what a person is entering worked out, saved and submitted: the same input for all three', () => {
    api.preview(9, input).subscribe();
    api.update(9, { ...input, version: 41 }).subscribe();
    api.submit(9, { ...input, version: 41, stamp: 'stamp-1' }).subscribe();

    expect(sentTo(`${BASE}/9/preview`)).toEqual(['POST', input]);
    expect(sentTo(`${BASE}/9`)).toEqual(['PUT', { ...input, version: 41 }]);
    expect(sentTo(`${BASE}/9/submit`)).toEqual(['POST', { ...input, version: 41, stamp: 'stamp-1' }]);
  });

  it('is approved, returned and taken back by the version the person has looked at', () => {
    api.approve(9, 42).subscribe();
    api.sendBack(9, 42, 'Ask again.').subscribe();
    api.changeAgain(9, 42).subscribe();

    expect(sentTo(`${BASE}/9/approve`)).toEqual(['POST', { version: 42 }]);
    expect(sentTo(`${BASE}/9/return`)).toEqual(['POST', { version: 42, reason: 'Ask again.' }]);
    expect(sentTo(`${BASE}/9/change-again`)).toEqual(['POST', { version: 42 }]);
  });

  it('searches the RFQs that can have one, at most fifty at a time', () => {
    const found: (readonly LookupOption<number>[])[] = [];
    api.findRfqs(' gaskets ').subscribe((options) => found.push(options));
    api.findRfqs('').subscribe((options) => found.push(options));

    http.expectOne(`${BASE}/rfq-options?take=50&search=gaskets`).flush([costSheetRfq(7), costSheetRfq(8, { title: null })]);
    http.expectOne(`${BASE}/rfq-options?take=50`).flush([]);

    expect(found).toEqual([
      [
        { value: 7, label: 'RFQ-26-00007', description: 'Gaskets, valves and bolts · Example Gas Operations' },
        { value: 8, label: 'RFQ-26-00008', description: 'Example Gas Operations' },
      ],
      [],
    ]);
  });

  it('searches the RFQs that have one, to narrow the list by, and names one by its id', () => {
    let found: readonly LookupOption<number>[] = [];
    let named: LookupOption<number> | null | undefined;
    let nobody: LookupOption<number> | null | undefined;
    api.findCostedRfqs('RFQ-26').subscribe((options) => (found = options));
    api.rfqById(7).subscribe((option) => (named = option));
    api.rfqById(99).subscribe((option) => (nobody = option));

    http.expectOne(`${BASE}/rfq-options?take=50&search=RFQ-26&costed=true`).flush([costSheetRfq(7)]);
    http.expectOne(`${BASE}/rfq-options?ids=7`).flush([costSheetRfq(7, { title: null })]);
    http.expectOne(`${BASE}/rfq-options?ids=99`).flush([]);

    expect(found).toEqual([{ value: 7, label: 'RFQ-26-00007', description: 'Gaskets, valves and bolts · Example Gas Operations' }]);
    expect(named).toEqual({ value: 7, label: 'RFQ-26-00007', description: 'Example Gas Operations' });
    expect(nobody).toBeNull();
  });
});
