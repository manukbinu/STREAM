import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import type { ProductGroupImportResult } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

const BASE = '/api/v1/procurement/product-groups';

const RESULT: ProductGroupImportResult = {
  committed: false,
  rowsRead: 3,
  main: 1,
  sub: 1,
  product: 1,
  added: 3,
  changed: 0,
  unchanged: 0,
  refused: 0,
  notInFile: 0,
  remarks: [],
  remarksTotal: 0,
};

describe('the calls of the product groups', () => {
  let http: HttpTestingController;
  let api: ProductGroupsApi;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(ProductGroupsApi);
  });

  afterEach(() => http.verify());

  it('asks the list for its page, with the type and the main group it is narrowed to', () => {
    api.list({ page: 1, pageSize: 25, sortBy: 'number', sortDirection: 'asc', status: 'all', level: 'sub', mainGroupId: '10' }).subscribe();

    const request = http.expectOne((candidate) => candidate.url === BASE);
    expect(request.request.params.get('level')).toBe('sub');
    expect(request.request.params.get('mainGroupId')).toBe('10');
    expect(request.request.params.get('sortBy')).toBe('number');
    request.flush({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0, hasPrevious: false, hasNext: false });
  });

  it('is where the list is printed and exported from', () => {
    expect(api.address()).toBe(BASE);
  });

  it.each(['main', 'sub'] as const)('asks for the active %s groups, for a dropdown', (level) => {
    api.options(level).subscribe();

    const request = http.expectOne((candidate) => candidate.url === `${BASE}/options`);
    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('level')).toBe(level);
    request.flush([]);
  });

  it('sends a file to be read, and says that nothing is to be saved', () => {
    const file = new File(['xlsx'], 'groups.xlsx');

    api.checkImport(file).subscribe((result) => expect(result.committed).toBe(false));

    const request = http.expectOne((candidate) => candidate.url === `${BASE}/import`);
    expect(request.request.method).toBe('POST');
    expect(request.request.params.get('commit')).toBe('false');
    expect(request.request.body).toBeInstanceOf(FormData);
    expect((request.request.body as FormData).get('file')).toBe(file);
    request.flush(RESULT);
  });

  it('sends a file to be imported, and says that it is to be saved', () => {
    const file = new File(['xlsx'], 'groups.xlsx');

    api.import(file).subscribe((result) => expect(result.committed).toBe(true));

    const request = http.expectOne((candidate) => candidate.url === `${BASE}/import`);
    expect(request.request.method).toBe('POST');
    expect(request.request.params.get('commit')).toBe('true');
    expect((request.request.body as FormData).get('file')).toBe(file);
    request.flush({ ...RESULT, committed: true });
  });
});
