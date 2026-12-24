import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ChargeTypeChoice } from './charge-type-models';
import { ChargeTypesApi } from './charge-types-api';

const BASE = '/api/v1/operations/charge-types';

describe('ChargeTypesApi', () => {
  let api: ChargeTypesApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ChargeTypesApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('is asked of the Operations module, as any list is', () => {
    api.list({ page: 1, status: 'all' }).subscribe();
    api.create({ code: 'DEMUR', name: 'Demurrage', description: null, isActive: true }).subscribe();

    http.expectOne(`${BASE}?page=1&status=all`);
    expect(http.expectOne(BASE).request.method).toBe('POST');
  });

  it('has the ones a charge can be given', () => {
    let offered: readonly ChargeTypeChoice[] = [];
    api.choices().subscribe((types) => (offered = types));

    http.expectOne(`${BASE}/options`).flush([{ id: 1, code: 'SHIP', name: 'Shipping' }]);

    expect(offered).toEqual([{ id: 1, code: 'SHIP', name: 'Shipping' }]);
  });
});
