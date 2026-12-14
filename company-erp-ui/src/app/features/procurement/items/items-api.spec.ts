import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { ItemsApi } from './items-api';

describe('ItemsApi', () => {
  let api: ItemsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ItemsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the ID to propose, and says nothing when there is none to follow yet', () => {
    const codes: (string | null)[] = [];
    api.nextCode().subscribe((code) => codes.push(code));
    http.expectOne('/api/v1/procurement/items/next-code').flush({ code: 'SED-I002' });
    api.nextCode().subscribe((code) => codes.push(code));
    http.expectOne('/api/v1/procurement/items/next-code').flush({ code: null });

    expect(codes).toEqual(['SED-I002', null]);
  });

  it('asks who an enquiry for an item goes to, and where they were found', () => {
    const answer = vi.fn();
    api.suppliersOf(7).subscribe(answer);

    http.expectOne('/api/v1/procurement/items/7/suppliers').flush({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003' }] });

    expect(answer).toHaveBeenCalledWith({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003' }] });
  });

  it('asks the lists its form chooses from where they are kept: Procurement for what an item has, Operations for customers and suppliers', () => {
    api.productGroups().subscribe();
    api.units().subscribe();
    api.manufacturers().subscribe();
    api.customers().subscribe();
    api.supplierIds().subscribe();

    for (const url of [
      '/api/v1/procurement/product-groups/options',
      '/api/v1/procurement/units-of-measure/options',
      '/api/v1/procurement/manufacturers/options',
      '/api/v1/operations/customers/options',
      // Suppliers are chosen by their ID, and this answer has nothing else to show.
      '/api/v1/operations/suppliers/id-options',
    ]) {
      http.expectOne(url).flush([]);
    }
  });
});
