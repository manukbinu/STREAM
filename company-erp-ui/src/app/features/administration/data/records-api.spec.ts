import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { BranchesApi } from '../branches/branches-api';
import { CompaniesApi } from '../companies/companies-api';
import { RolesApi } from '../roles/roles-api';
import type { RecordsApi } from '@erp/core/records';
import { UsersApi } from '../users/users-api';

describe('the Administration APIs', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);

  it.each([
    ['companies', () => TestBed.inject(CompaniesApi)],
    ['branches', () => TestBed.inject(BranchesApi)],
    ['users', () => TestBed.inject(UsersApi)],
    ['roles', () => TestBed.inject(RolesApi)],
  ] as const)('talks to /api/v1/administration/%s', (resource, api) => {
    const records = api() as RecordsApi<unknown, unknown, unknown, unknown>;

    records.list({ page: 2, pageSize: 25, sortBy: 'name', sortDirection: 'asc', search: 'north', status: 'all', empty: '' }).subscribe();
    const list = http().expectOne((request) => request.url === `/api/v1/administration/${resource}`);
    expect(list.request.method).toBe('GET');
    expect(list.request.params.keys().sort()).toEqual(['page', 'pageSize', 'search', 'sortBy', 'sortDirection', 'status']);
    expect(list.request.params.get('search')).toBe('north');
    list.flush({ items: [], page: 2, pageSize: 25, totalCount: 0, totalPages: 0, hasPrevious: true, hasNext: false });

    records.get(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5`).request.method).toBe('GET');

    records.create({ code: 'A' }).subscribe();
    const create = http().expectOne(`/api/v1/administration/${resource}`);
    expect(create.request.method).toBe('POST');
    expect(create.request.body).toEqual({ code: 'A' });

    records.update(5, { version: 7 }).subscribe();
    const update = http().expectOne(`/api/v1/administration/${resource}/5`);
    expect(update.request.method).toBe('PUT');
    expect(update.request.body).toEqual({ version: 7 });

    records.activate(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5/activate`).request.method).toBe('POST');
    records.deactivate(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5/deactivate`).request.method).toBe('POST');
    records.remove(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5`).request.method).toBe('DELETE');
    records.restore(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5/restore`).request.method).toBe('POST');
  });

  it('resets a password and reads and saves a person\'s access', () => {
    const users = TestBed.inject(UsersApi);

    users.resetPassword(5, 'a new password').subscribe();
    const reset = http().expectOne('/api/v1/administration/users/5/reset-password');
    expect(reset.request.method).toBe('POST');
    expect(reset.request.body).toEqual({ newPassword: 'a new password' });

    users.access(5).subscribe();
    expect(http().expectOne('/api/v1/administration/users/5/access').request.method).toBe('GET');

    users.saveAccess(5, { version: 3, roleIds: [1], companies: [], defaultCompanyId: null, defaultBranchId: null }).subscribe();
    const save = http().expectOne('/api/v1/administration/users/5/access');
    expect(save.request.method).toBe('PUT');
    expect(save.request.body).toMatchObject({ version: 3, roleIds: [1] });
  });
});
