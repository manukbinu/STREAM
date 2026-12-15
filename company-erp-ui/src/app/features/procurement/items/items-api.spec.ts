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

  it('asks for the supplier IDs that go with what was typed, by ID and nothing else, and for no search when nothing was typed', () => {
    const found = vi.fn();
    api.supplierIds('  s00 ').subscribe(found);
    const typed = http.expectOne((request) => request.url === '/api/v1/operations/suppliers/id-options');
    expect(typed.request.method).toBe('GET');
    expect(typed.request.params.get('search')).toBe('s00');
    expect(typed.request.params.has('ids')).toBe(false);
    typed.flush([{ id: 3, code: 'SED-S003' }]);
    expect(found).toHaveBeenCalledWith([{ id: 3, code: 'SED-S003' }]);

    api.supplierIds('   ').subscribe();
    const nothing = http.expectOne((request) => request.url === '/api/v1/operations/suppliers/id-options');
    expect(nothing.request.params.has('search')).toBe(false);
    nothing.flush([]);
  });

  it('asks for the suppliers it already holds by their ids, which are answered whatever their status', () => {
    api.supplierIds('', [3, 9]).subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/operations/suppliers/id-options');
    expect(request.request.params.get('ids')).toBe('3,9');
    expect(request.request.params.has('search')).toBe(false);
    request.flush([]);
  });

  it('asks which manufacturers a supplier deals in, which is what it can be approved for on an item', () => {
    const found = vi.fn();
    api.manufacturersOfSupplier(3).subscribe(found);

    const request = http.expectOne('/api/v1/procurement/items/suppliers/3/manufacturers');
    expect(request.request.method).toBe('GET');
    request.flush([{ id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' }]);
    expect(found).toHaveBeenCalledWith([{ id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' }]);
  });

  it('asks the lists its form chooses from where they are kept: Procurement for what an item has, Operations for customers and suppliers', () => {
    api.productGroups().subscribe();
    api.units().subscribe();
    api.customers().subscribe();
    api.supplierIds().subscribe();

    for (const url of [
      '/api/v1/procurement/product-groups/options',
      '/api/v1/procurement/units-of-measure/options',
      '/api/v1/operations/customers/options',
      // Suppliers are chosen by their ID, and this answer has nothing else to show.
      '/api/v1/operations/suppliers/id-options',
    ]) {
      http.expectOne(url).flush([]);
    }
  });
});
