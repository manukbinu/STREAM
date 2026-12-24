import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { DeletedRecordsApi } from './deleted-records-api';
import { DELETED_TYPES, type DeletedType } from './deleted-types';

const typeOf = (key: string) => DELETED_TYPES.find((type) => type.key === key) as DeletedType;

describe('DeletedRecordsApi', () => {
  let api: DeletedRecordsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(DeletedRecordsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it("asks an Administration record's own API for its deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('companies'), { page: 1 }).subscribe();
    api.get(typeOf('companies'), 5).subscribe();
    api.restore(typeOf('companies'), 5).subscribe();

    http.expectOne('/api/v1/administration/companies?page=1&status=deleted');
    http.expectOne('/api/v1/administration/companies/5?includeDeleted=true');
    expect(http.expectOne('/api/v1/administration/companies/5/restore').request.method).toBe('POST');
  });

  it("asks Procurement's own APIs for the deleted records of its lists, for one of them, and to restore it", () => {
    for (const [key, id] of [
      ['items', 3],
      ['product-groups', 7],
      ['units-of-measure', 6],
      ['product-certificates', 8],
    ] as const) {
      api.list(typeOf(key), { page: 1 }).subscribe();
      api.get(typeOf(key), id).subscribe();
      api.restore(typeOf(key), id).subscribe();

      http.expectOne(`/api/v1/procurement/${key}?page=1&status=deleted`);
      http.expectOne(`/api/v1/procurement/${key}/${id}?includeDeleted=true`);
      expect(http.expectOne(`/api/v1/procurement/${key}/${id}/restore`).request.method).toBe('POST');
    }
  });

  it("asks the RFQs' own API for the deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('rfqs'), { page: 1 }).subscribe();
    api.get(typeOf('rfqs'), 7).subscribe();
    api.restore(typeOf('rfqs'), 7).subscribe();

    http.expectOne('/api/v1/operations/rfqs?page=1&status=deleted');
    http.expectOne('/api/v1/operations/rfqs/7?includeDeleted=true');
    expect(http.expectOne('/api/v1/operations/rfqs/7/restore').request.method).toBe('POST');
  });

  it("asks the supplier quotations' own API for the deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('supplier-quotations'), { page: 1 }).subscribe();
    api.get(typeOf('supplier-quotations'), 5).subscribe();
    api.restore(typeOf('supplier-quotations'), 5).subscribe();

    http.expectOne('/api/v1/operations/supplier-quotations?page=1&status=deleted');
    http.expectOne('/api/v1/operations/supplier-quotations/5?includeDeleted=true');
    expect(http.expectOne('/api/v1/operations/supplier-quotations/5/restore').request.method).toBe('POST');
  });

  it("asks the price comparisons' own API for the deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('price-comparisons'), { page: 1 }).subscribe();
    api.get(typeOf('price-comparisons'), 5).subscribe();
    api.restore(typeOf('price-comparisons'), 5).subscribe();

    http.expectOne('/api/v1/operations/price-comparisons?page=1&status=deleted');
    http.expectOne('/api/v1/operations/price-comparisons/5?includeDeleted=true');
    expect(http.expectOne('/api/v1/operations/price-comparisons/5/restore').request.method).toBe('POST');
  });

  it("asks the cost sheets' own API for the deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('cost-sheets'), { page: 1 }).subscribe();
    api.get(typeOf('cost-sheets'), 9).subscribe();
    api.restore(typeOf('cost-sheets'), 9).subscribe();

    http.expectOne('/api/v1/operations/cost-sheets?page=1&status=deleted');
    http.expectOne('/api/v1/operations/cost-sheets/9?includeDeleted=true');
    expect(http.expectOne('/api/v1/operations/cost-sheets/9/restore').request.method).toBe('POST');
  });

  it("asks the proposals' own API for the deleted ones, for one of them, and to restore it", () => {
    api.list(typeOf('proposals'), { page: 1 }).subscribe();
    api.get(typeOf('proposals'), 9).subscribe();
    api.restore(typeOf('proposals'), 9).subscribe();

    http.expectOne('/api/v1/operations/proposals?page=1&status=deleted');
    http.expectOne('/api/v1/operations/proposals/9?includeDeleted=true');
    expect(http.expectOne('/api/v1/operations/proposals/9/restore').request.method).toBe('POST');
  });

  it('asks the themes for their deleted ones where they are kept', () => {
    api.list(typeOf('themes'), { page: 1 }).subscribe();
    api.get(typeOf('themes'), 3).subscribe();
    api.restore(typeOf('themes'), 3).subscribe();

    http.expectOne('/api/v1/settings/themes/deleted?page=1&status=deleted');
    http.expectOne('/api/v1/settings/themes/deleted/3');
    expect(http.expectOne('/api/v1/settings/themes/3/restore').request.method).toBe('POST');
  });
});
