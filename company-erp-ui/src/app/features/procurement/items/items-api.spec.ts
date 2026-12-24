import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { MANUFACTURER_NUMBERS, type ItemDetail, type ItemInput, type ItemManufacturer, type ItemManufacturerInput, type ManufacturerNumberValues } from './item-models';
import { ItemsApi } from './items-api';

/** The numbers of a manufacturer of an item as they are sent and received: the ones given, and none for the others. */
const numbers = (given: Partial<ManufacturerNumberValues>): ManufacturerNumberValues => Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, given[key] ?? null])) as ManufacturerNumberValues;

/** What the form sends for the two manufacturers of an item, each with the numbers it gives it. */
const LINES: readonly ItemManufacturerInput[] = [
  { manufacturerId: 9, ...numbers({ partNumber: 'AF-100', modelNumber: 'M-7', assemblyNumber: 'A-1' }) },
  { manufacturerId: 6, ...numbers({ serialNumber: 'S-9', drawingNumber: 'D-4', positionNumber: 'P-2', tagNumber: 'T-3' }) },
];

/** What the form sends for an item that may come from two manufacturers. */
const INPUT: ItemInput = {
  code: 'SED-I001',
  productGroupCode: null,
  adnocMaterialNumber: null,
  name: 'Hex bolt M8',
  specification: null,
  productGroupId: 8,
  unitId: 2,
  manufacturers: LINES,
  isActive: true,
  customerCodes: [],
  suppliers: [],
};

/** The manufacturers of the item as the server sends them back: each by its id, with the label it is named by and the numbers it gives the item. */
const MAKERS: readonly ItemManufacturer[] = [
  { id: 9, name: '29010111 · Alpha Bolts', ...numbers({ partNumber: 'AF-100', modelNumber: 'M-7', assemblyNumber: 'A-1' }) },
  { id: 6, name: '29010420 · Acme Fasteners', ...numbers({ serialNumber: 'S-9', drawingNumber: 'D-4', positionNumber: 'P-2', tagNumber: 'T-3' }) },
];

/** The item as the server sends it back. */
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
  manufacturers: MAKERS,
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

    http.expectOne('/api/v1/procurement/items/7/suppliers').flush({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] });

    expect(answer).toHaveBeenCalledWith({ basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] });
  });

  it('asks for the suppliers that go with what was typed, and for no search when nothing was typed', () => {
    const found = vi.fn();
    api.supplierIds('  s00 ').subscribe(found);
    const typed = http.expectOne((request) => request.url === '/api/v1/operations/suppliers/id-options');
    expect(typed.request.method).toBe('GET');
    expect(typed.request.params.get('search')).toBe('s00');
    expect(typed.request.params.has('ids')).toBe(false);
    typed.flush([{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }]);
    expect(found).toHaveBeenCalledWith([{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }]);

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

  it('sends the whole list of the manufacturers of an item with it, a line each with the numbers it gives the item, in the order the form holds them', () => {
    const saved = vi.fn();
    api.create(INPUT).subscribe(saved);

    const request = http.expectOne('/api/v1/procurement/items');
    expect(request.request.method).toBe('POST');
    expect(request.request.body.manufacturers).toEqual(LINES);
    expect(request.request.body.manufacturers.map((line: ItemManufacturerInput) => line.manufacturerId)).toEqual([9, 6]);
    request.flush(DETAIL);
    expect(saved).toHaveBeenCalledWith(DETAIL);
  });

  it('sends each of the numbers of a line under the name the server knows it by, and nothing the server does not', () => {
    api.create(INPUT).subscribe();

    const request = http.expectOne('/api/v1/procurement/items');
    // The names are written out once, here, so that calling one something else is seen: everything else follows MANUFACTURER_NUMBERS.
    expect(Object.keys(request.request.body.manufacturers[0]).sort()).toEqual(
      ['manufacturerId', 'partNumber', 'modelNumber', 'serialNumber', 'drawingNumber', 'positionNumber', 'tagNumber', 'assemblyNumber'].sort(),
    );
    expect(MANUFACTURER_NUMBERS.map(({ key }) => key)).toEqual(['partNumber', 'modelNumber', 'serialNumber', 'drawingNumber', 'positionNumber', 'tagNumber', 'assemblyNumber']);
    request.flush(DETAIL);
  });

  it('does not send a single manufacturer, a list of their ids or a part number of the item any more: the server would not know them', () => {
    api.create(INPUT).subscribe();

    const body = http.expectOne('/api/v1/procurement/items').request.body as Record<string, unknown>;
    for (const gone of ['manufacturerId', 'manufacturerIds', 'manufacturerPartNumber']) {
      expect(gone in body).toBe(false);
    }
  });

  it('changes an item with its manufacturers as they are: an empty list takes them all away, and none leaves them as they are', () => {
    api.update(7, { ...INPUT, manufacturers: [], version: 3 }).subscribe();
    const clearing = http.expectOne('/api/v1/procurement/items/7');
    expect(clearing.request.method).toBe('PUT');
    expect(clearing.request.body).toMatchObject({ manufacturers: [], version: 3 });
    clearing.flush(DETAIL);

    api.update(7, { ...INPUT, manufacturers: null, version: 3 }).subscribe();
    const leaving = http.expectOne('/api/v1/procurement/items/7');
    expect(leaving.request.body.manufacturers).toBeNull();
    leaving.flush(DETAIL);
  });

  it('reads an item with its manufacturers, each by id and by label and with each number it gives the item, a deleted one included, as the server writes them', () => {
    const found = vi.fn();
    api.get(7).subscribe(found);

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items/7');
    expect(request.request.params.get('includeDeleted')).toBe('true');
    request.flush(DETAIL);

    expect(found).toHaveBeenCalledWith(expect.objectContaining({ manufacturers: MAKERS }));
    const read = found.mock.calls[0][0].manufacturers[0] as ItemManufacturer;
    expect(read).toMatchObject({ id: 9, name: '29010111 · Alpha Bolts', partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: null, assemblyNumber: 'A-1' });
    expect('manufacturerIds' in found.mock.calls[0][0]).toBe(false);
    expect('manufacturerPartNumber' in found.mock.calls[0][0]).toBe(false);
  });

  it('lists the items that have a manufacturer among their own by asking for its id, and reads each row\'s manufacturers as their labels and its part numbers', () => {
    const page = vi.fn();
    api.list({ page: 1, pageSize: 25, manufacturerId: 6 }).subscribe(page);

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/procurement/items');
    expect(request.request.params.get('manufacturerId')).toBe('6');
    request.flush({
      items: [{ id: 7, code: 'SED-I001', manufacturers: ['29010111 · Alpha Bolts', '29010420 · Acme Fasteners'], partNumbers: ['AF-100'] }],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
      hasPrevious: false,
      hasNext: false,
    });

    expect(page.mock.calls[0][0].items[0].manufacturers).toEqual(['29010111 · Alpha Bolts', '29010420 · Acme Fasteners']);
    expect(page.mock.calls[0][0].items[0].partNumbers).toEqual(['AF-100']);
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
