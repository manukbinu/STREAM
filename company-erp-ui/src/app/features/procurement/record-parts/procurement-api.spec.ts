import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import type { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { ItemCategoriesApi } from '../item-categories/item-categories-api';
import { ItemsApi } from '../items/items-api';
import { ManufacturersApi } from '../manufacturers/manufacturers-api';
import { ProductGroupsApi } from '../product-groups/product-groups-api';
import { UnitsOfMeasureApi } from '../units-of-measure/units-of-measure-api';
import type { ProcurementApi } from './procurement-api';

describe('the calls of the Procurement lists', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  describe.each([
    ['units of measure', 'units-of-measure', UnitsOfMeasureApi],
    ['item categories', 'item-categories', ItemCategoriesApi],
    ['manufacturers', 'manufacturers', ManufacturersApi],
    ['product groups', 'product-groups', ProductGroupsApi],
    ['items', 'items', ItemsApi],
  ] as const)('%s', (_name, resource, api) => {
    const base = `/api/v1/procurement/${resource}`;
    const calls = (): ProcurementApi<unknown, unknown, { readonly name: string }> =>
      TestBed.inject(api as Type<unknown>) as ProcurementApi<unknown, unknown, { readonly name: string }>;

    it('asks a page of the list with the list query, under the Procurement module', () => {
      calls().list({ page: 2, pageSize: 25, sortBy: 'name', sortDirection: 'asc', search: 'bolt', status: 'active' }).subscribe();

      const request = http.expectOne((candidate) => candidate.url === base);
      expect(request.request.method).toBe('GET');
      expect(request.request.params.get('page')).toBe('2');
      expect(request.request.params.get('sortBy')).toBe('name');
      expect(request.request.params.get('search')).toBe('bolt');
      expect(request.request.params.get('status')).toBe('active');
      request.flush({ items: [], page: 2, pageSize: 25, totalCount: 0, totalPages: 0, hasPrevious: false, hasNext: false });
    });

    it('reads one record, a deleted one too, so that View works on a row of the Deleted filter', () => {
      calls().get(7).subscribe();

      http.expectOne(`${base}/7?includeDeleted=true`).flush({});
    });

    it('adds a record, and changes one with the version it was read with', () => {
      calls().create({ name: 'New' }).subscribe();
      const created = http.expectOne(base);
      expect(created.request.method).toBe('POST');
      expect(created.request.body).toEqual({ name: 'New' });
      created.flush({});

      calls().update(7, { name: 'Changed', version: 41 }).subscribe();
      const changed = http.expectOne(`${base}/7`);
      expect(changed.request.method).toBe('PUT');
      expect(changed.request.body).toEqual({ name: 'Changed', version: 41 });
      changed.flush({});
    });

    it('switches a record on and off, deletes it and brings it back', () => {
      const api = calls();
      api.activate(7).subscribe();
      api.deactivate(7).subscribe();
      api.remove(7).subscribe();
      api.restore(7).subscribe();

      const activate = http.expectOne(`${base}/7/activate`);
      const deactivate = http.expectOne(`${base}/7/deactivate`);
      const remove = http.expectOne(`${base}/7`);
      const restore = http.expectOne(`${base}/7/restore`);
      expect([activate.request.method, deactivate.request.method, remove.request.method, restore.request.method]).toEqual(['POST', 'POST', 'DELETE', 'POST']);
      // Switching off takes no reason here, as it does for a supplier or a customer.
      expect(deactivate.request.body).toBeNull();
      [activate, deactivate, remove, restore].forEach((request) => request.flush({}));
    });
  });
});
