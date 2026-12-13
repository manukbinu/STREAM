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

  it('asks Procurement for the manufacturers and the item categories a supplier can be said to deal in', () => {
    const manufacturers = vi.fn();
    const categories = vi.fn();
    api.manufacturers().subscribe(manufacturers);
    api.itemCategories().subscribe(categories);

    http.expectOne('/api/v1/procurement/manufacturers/options').flush([{ id: 1, name: 'Acme Fasteners' }]);
    http.expectOne('/api/v1/procurement/item-categories/options').flush([{ id: 2, name: 'Fasteners' }]);

    expect(manufacturers).toHaveBeenCalledWith([{ id: 1, name: 'Acme Fasteners' }]);
    expect(categories).toHaveBeenCalledWith([{ id: 2, name: 'Fasteners' }]);
  });
});
