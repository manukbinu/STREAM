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

  it('asks the themes for their deleted ones where they are kept', () => {
    api.list(typeOf('themes'), { page: 1 }).subscribe();
    api.get(typeOf('themes'), 3).subscribe();
    api.restore(typeOf('themes'), 3).subscribe();

    http.expectOne('/api/v1/settings/themes/deleted?page=1&status=deleted');
    http.expectOne('/api/v1/settings/themes/deleted/3');
    expect(http.expectOne('/api/v1/settings/themes/3/restore').request.method).toBe('POST');
  });
});
