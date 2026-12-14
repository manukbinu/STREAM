import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { SuppliersApi } from './suppliers-api';

describe('SuppliersApi', () => {
  let api: SuppliersApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(SuppliersApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks Procurement for the manufacturers and the main groups and sub groups a supplier can be said to deal in, each group named by its number and description', () => {
    const manufacturers = vi.fn();
    const groups = vi.fn();
    api.manufacturers().subscribe(manufacturers);
    api.productGroups().subscribe(groups);

    http
      .expectOne('/api/v1/procurement/manufacturers/options')
      .flush([{ id: 1, name: 'Acme Fasteners' }]);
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

    expect(manufacturers).toHaveBeenCalledWith([{ id: 1, name: 'Acme Fasteners' }]);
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
});
