import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import type { SupplierImportResult } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

const BASE = '/api/v1/operations/suppliers';

const RESULT: SupplierImportResult = {
  committed: false,
  rowsRead: 21521,
  rowsLeftOut: 146,
  rowsRefused: 0,
  suppliers: { added: 1462, existing: 0 },
  manufacturers: { added: 5679, existing: 0 },
  items: { added: 30, existing: 1142 },
  itemSuppliers: { added: 16717, existing: 0 },
  supplierManufacturers: { added: 6160, existing: 0 },
  approvals: { added: 21375, existing: 0 },
  itemManufacturers: { added: 9432, existing: 0 },
  supplierGroups: { added: 2051, existing: 0 },
  remarks: [],
  remarksTotal: 0,
};

describe('SuppliersApi', () => {
  let api: SuppliersApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(SuppliersApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the active supplier categories of the company, each saying whether it is the Manufacturer one', () => {
    const found = vi.fn();
    api.supplierCategories().subscribe(found);

    const request = http.expectOne('/api/v1/operations/supplier-categories/options');
    expect(request.request.method).toBe('GET');
    request.flush([
      { id: 5, code: 'STOCKIST', name: 'Stockist', isManufacturer: false },
      { id: 9, code: 'MANUFACTURER', name: 'Manufacturer', isManufacturer: true },
    ]);

    expect(found).toHaveBeenCalledWith([
      { id: 5, code: 'STOCKIST', name: 'Stockist', isManufacturer: false },
      { id: 9, code: 'MANUFACTURER', name: 'Manufacturer', isManufacturer: true },
    ]);
  });

  it('asks Procurement for the main groups and sub groups a supplier can be said to deal in, each named by its number and description (the manufacturers are asked of the server as the person types: ManufacturerSearch)', () => {
    const groups = vi.fn();
    api.productGroups().subscribe(groups);

    http.expectOne('/api/v1/procurement/product-groups/options').flush([
      { id: 2, level: 'main', number: '12', description: 'Fasteners', mainGroup: null },
      {
        id: 3,
        level: 'sub',
        number: '1210',
        description: 'Bolts',
        mainGroup: { id: 2, number: '12', description: 'Fasteners' },
      },
    ]);

    expect(groups).toHaveBeenCalledWith([
      { id: 2, name: '12 — Fasteners' },
      { id: 3, name: '1210 — Bolts' },
    ]);
  });

  it('searches the active items by what was typed, a few at a time, and asks for the first ones when nothing was', () => {
    const found = vi.fn();
    api.findItems('  hex bolt ').subscribe(found);
    const typed = http.expectOne((request) => request.url === '/api/v1/procurement/items/options');
    expect(typed.request.params.get('search')).toBe('hex bolt');
    expect(typed.request.params.get('take')).toBe('50');
    typed.flush([{ id: 31, code: 'ITM-00031', name: 'Hex bolt M8', unitId: 1, unitCode: 'EA' }]);

    api.findItems('').subscribe();
    const nothing = http.expectOne((request) => request.url === '/api/v1/procurement/items/options');
    expect(nothing.request.params.has('search')).toBe(false);
    nothing.flush([]);

    expect(found).toHaveBeenCalledWith([{ id: 31, code: 'ITM-00031', name: 'Hex bolt M8', unitId: 1, unitCode: 'EA' }]);
  });
  describe('importing an approved vendor list', () => {
    it('sends a file to be read, with the vendors to leave out as text beside it, and says that nothing is to be saved', () => {
      const file = new File(['xlsx'], 'Approved vendor list.xlsx');
      const found = vi.fn();

      api.checkImport(file, '91010452, 91010999').subscribe(found);

      const request = http.expectOne((candidate) => candidate.url === `${BASE}/import`);
      expect(request.request.method).toBe('POST');
      expect(request.request.params.get('commit')).toBe('false');
      expect(request.request.body).toBeInstanceOf(FormData);
      expect((request.request.body as FormData).get('file')).toBe(file);
      expect((request.request.body as FormData).get('leaveOut')).toBe('91010452, 91010999');
      request.flush(RESULT);
      expect(found).toHaveBeenCalledWith(RESULT);
    });

    it('sends a file to be imported, and says that it is to be saved', () => {
      const file = new File(['xlsx'], 'Approved vendor list.xlsx');
      const found = vi.fn();

      api.import(file, '91010452').subscribe(found);

      const request = http.expectOne((candidate) => candidate.url === `${BASE}/import`);
      expect(request.request.method).toBe('POST');
      expect(request.request.params.get('commit')).toBe('true');
      expect((request.request.body as FormData).get('file')).toBe(file);
      expect((request.request.body as FormData).get('leaveOut')).toBe('91010452');
      request.flush({ ...RESULT, committed: true });
      expect(found).toHaveBeenCalledWith({ ...RESULT, committed: true });
    });

    it('sends the leave-out text even when there is none, so that the server hears that nothing is to be left out', () => {
      api.checkImport(new File(['xlsx'], 'list.xlsx'), '').subscribe();

      const request = http.expectOne((candidate) => candidate.url === `${BASE}/import`);
      expect((request.request.body as FormData).get('leaveOut')).toBe('');
      request.flush(RESULT);
    });

    it('asks which vendors the company left out last time, and answers with their numbers', () => {
      const found = vi.fn();
      api.leftOut().subscribe(found);

      const request = http.expectOne(`${BASE}/import/left-out`);
      expect(request.request.method).toBe('GET');
      request.flush({ vendors: ['91010452'] });
      expect(found).toHaveBeenCalledWith(['91010452']);
    });
  });
});
