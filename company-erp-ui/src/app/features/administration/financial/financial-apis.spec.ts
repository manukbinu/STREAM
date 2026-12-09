import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { FinancialPeriodsApi } from './financial-periods/financial-periods-api';
import { FinancialYearsApi } from './financial-years/financial-years-api';
import type { LifecycleApi } from './lifecycle-api';
import type { LifecycleActionId } from './lifecycle';

describe('the financial APIs', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);

  it.each([
    ['financial-years', () => TestBed.inject(FinancialYearsApi)],
    ['financial-periods', () => TestBed.inject(FinancialPeriodsApi)],
  ] as const)('talks to /api/v1/administration/%s, as every record of Administration does', (resource, api) => {
    const records = api() as LifecycleApi<unknown, unknown, unknown, unknown>;

    records.list({ page: 2, pageSize: 25, sortBy: 'startDate', sortDirection: 'desc', search: 'fy', status: 'all', lifecycle: 'Open', financialYearId: 41, empty: '' }).subscribe();
    const list = http().expectOne((request) => request.url === `/api/v1/administration/${resource}`);
    expect(list.request.method).toBe('GET');
    expect(list.request.params.keys().sort()).toEqual(['financialYearId', 'lifecycle', 'page', 'pageSize', 'search', 'sortBy', 'sortDirection', 'status']);
    expect(list.request.params.get('lifecycle')).toBe('Open');
    expect(list.request.params.get('financialYearId')).toBe('41');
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

    for (const [call, path] of [
      [() => records.activate(5), 'activate'],
      [() => records.deactivate(5), 'deactivate'],
      [() => records.restore(5), 'restore'],
    ] as const) {
      call().subscribe();
      expect(http().expectOne(`/api/v1/administration/${resource}/5/${path}`).request.method).toBe('POST');
    }
    records.remove(5).subscribe();
    expect(http().expectOne(`/api/v1/administration/${resource}/5`).request.method).toBe('DELETE');
  });

  describe.each([
    ['financial-years', () => TestBed.inject(FinancialYearsApi)],
    ['financial-periods', () => TestBed.inject(FinancialPeriodsApi)],
  ] as const)('the life cycle of %s', (resource, api) => {
    const records = () => api() as LifecycleApi<unknown, unknown, unknown, unknown>;

    it.each(['open', 'close', 'lock'] as const)('%s is a POST of nothing', (action) => {
      records()[action](5).subscribe();

      const request = http().expectOne(`/api/v1/administration/${resource}/5/${action}`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toBeNull();
    });

    it('reopen is a POST with the reason', () => {
      records().reopen(5, 'The auditors found a mistake.').subscribe();

      const request = http().expectOne(`/api/v1/administration/${resource}/5/reopen`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ reason: 'The auditors found a mistake.' });
    });

    it.each([
      ['open', undefined, null],
      ['close', undefined, null],
      ['lock', undefined, null],
      ['reopen', 'Because.', { reason: 'Because.' }],
    ] as const)('runs %s by name', (action: LifecycleActionId, reason, body) => {
      records().run(action, 5, reason).subscribe();

      const request = http().expectOne(`/api/v1/administration/${resource}/5/${action}`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual(body);
    });

    it('takes an answer with no body as no record', () => {
      let answer: unknown = 'not yet';
      records().open(5).subscribe((value) => (answer = value));

      http().expectOne(`/api/v1/administration/${resource}/5/open`).flush(null);

      expect(answer).toBeNull();
    });
  });
});
