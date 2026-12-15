import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import type { ItemDetail, ItemInput } from './item-models';
import { ItemsApi } from './items-api';

/** What the form sends for an item that may come from two manufacturers. */
const INPUT: ItemInput = {
  code: 'SED-I001',
  productGroupCode: null,
  adnocMaterialNumber: null,
  name: 'Hex bolt M8',
  specification: null,
  productGroupId: 8,
  unitId: 2,
  manufacturerIds: [9, 6],
  manufacturerPartNumber: 'AF-100',
  isActive: true,
  customerCodes: [],
  suppliers: [],
};

/** The item as the server sends it back: its manufacturers by id, and each with the label it is named by. */
const DETAIL: ItemDetail = {
  id: 7,
  code: 'SED-I001',
  productGroupCode: null,
  adnocMaterialNumber: null,
  name: 'Hex bolt M8',
  specification: null,
  productGroupId: 8,
  mainGroup: { id: 4, number: '12', description: 'Fasteners' },
  subGroup: { id: 8, number: '1210', description: 'Bolts' },
  unitId: 2,
  unit: 'PCS',
  manufacturerIds: [9, 6],
  manufacturers: [
    { id: 9, name: '29010111 · Alpha Bolts' },
    { id: 6, name: '29010420 · Acme Fasteners' },
  ],
  manufacturerPartNumber: 'AF-100',
  isActive: true,
  customerCodes: [],
  suppliers: [],
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 3,
};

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

  it('sends the whole list of the manufacturers of an item with it, in the order the form holds them, and no single manufacturer', () => {
    const saved = vi.fn();
    api.create(INPUT).subscribe(saved);

    const request = http.expectOne('/api/v1/procurement/items');
    expect(request.request.method).toBe('POST');
    expect(request.request.body.manufacturerIds).toEqual([9, 6]);
    expect('manufacturerId' in (request.request.body as object)).toBe(false);
    request.flush(DETAIL);
    expect(saved).toHaveBeenCalledWith(DETAIL);
  });

  it('changes an item with its manufacturers as they are: an empty list takes them all away, and none leaves them as they are', () => {
    api.update(7, { ...INPUT, manufacturerIds: [], version: 3 }).subscribe();
    const clearing = http.expectOne('/api/v1/procurement/items/7');
    expect(clearing.request.method).toBe('PUT');
    expect(clearing.request.body).toMatchObject({ manufacturerIds: [], version: 3 });
    clearing.flush(DETAIL);

    api.update(7, { ...INPUT, manufacturerIds: null, version: 3 }).subscribe();
    const leaving = http.expectOne('/api/v1/procurement/items/7');
    expect(leaving.request.body.manufacturerIds).toBeNull();
    leaving.flush(DETAIL);
  });

  it('reads an item with its manufacturers by id and by label, a deleted one included, as the server writes them', () => {
    const found = vi.fn();
    api.get(7).subscribe(found);

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items/7');
    expect(request.request.params.get('includeDeleted')).toBe('true');
    request.flush(DETAIL);

    expect(found).toHaveBeenCalledWith(expect.objectContaining({ manufacturerIds: [9, 6], manufacturers: [{ id: 9, name: '29010111 · Alpha Bolts' }, { id: 6, name: '29010420 · Acme Fasteners' }] }));
  });

  it('lists the items that have a manufacturer among their own by asking for its id, and reads each row\'s manufacturers as their labels', () => {
    const page = vi.fn();
    api.list({ page: 1, pageSize: 25, manufacturerId: 6 }).subscribe(page);

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items');
    expect(request.request.params.get('manufacturerId')).toBe('6');
    request.flush({ items: [{ id: 7, code: 'SED-I001', manufacturers: ['29010111 · Alpha Bolts', '29010420 · Acme Fasteners'] }], page: 1, pageSize: 25, totalCount: 1, totalPages: 1, hasPrevious: false, hasNext: false });

    expect(page.mock.calls[0][0].items[0].manufacturers).toEqual(['29010111 · Alpha Bolts', '29010420 · Acme Fasteners']);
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
