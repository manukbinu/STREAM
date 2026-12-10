import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { ActivityLogApi, toHttpParams } from './activity-log-api';

const BASE = '/api/v1/administration/activity-logs';

describe('ActivityLogApi', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const api = () => TestBed.inject(ActivityLogApi);

  describe('the list', () => {
    it('asks for a page with its limit and its cursor, and nothing that is blank', () => {
      api().list({ limit: 50, before: 'abc123', search: '', userId: '' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(request.request.method).toBe('GET');
      expect(request.request.params.keys().sort()).toEqual(['before', 'limit']);
      expect(request.request.params.get('limit')).toBe('50');
      expect(request.request.params.get('before')).toBe('abc123');
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('asks for the newer page with `after`', () => {
      api().list({ limit: 25, after: 'zzz' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(request.request.params.get('after')).toBe('zzz');
      expect(request.request.params.has('before')).toBe(false);
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('sends every filter under the name the server has for it', () => {
      api()
        .list({ limit: 50, search: 'ada', userId: '7', companyId: '1', branchId: '11', financialPeriodId: '301', module: 'Administration', section: 'Basic', entity: 'FinancialYear', recordId: '41', sourceService: 'administration' })
        .subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(Object.fromEntries(request.request.params.keys().map((key) => [key, request.request.params.get(key)]))).toEqual({
        limit: '50',
        search: 'ada',
        userId: '7',
        companyId: '1',
        branchId: '11',
        financialPeriodId: '301',
        module: 'Administration',
        section: 'Basic',
        entity: 'FinancialYear',
        recordId: '41',
        sourceService: 'administration',
      });
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('repeats the activity type once for each of them', () => {
      api().list({ limit: 50, activityType: ['Create', 'Update'] }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(request.request.params.getAll('activityType')).toEqual(['Create', 'Update']);
      expect(request.request.urlWithParams).toContain('activityType=Create&activityType=Update');
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('leaves out an empty list and the blanks in one', () => {
      api().list({ limit: 50, activityType: [] }).subscribe();
      const none = http().expectOne((candidate) => candidate.url === BASE);
      expect(none.request.params.has('activityType')).toBe(false);
      none.flush({ items: [], olderCursor: null, newerCursor: null });

      api().list({ limit: 50, activityType: ['', 'Login'] }).subscribe();
      const some = http().expectOne((candidate) => candidate.url === BASE);
      expect(some.request.params.getAll('activityType')).toEqual(['Login']);
      some.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('asks for the days of a range as the moments the person\'s own days begin and end, whatever time zone they are in', () => {
      api().list({ limit: 50, from: '2026-12-09', to: '2026-12-10' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(request.request.params.get('from')).toBe(new Date(2026, 11, 9).toISOString());
      expect(new Date(request.request.params.get('to') as string).getTime()).toBe(new Date(2026, 11, 11).getTime() - 1);
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('says the end of the last day to the microsecond, so that no entry of its last millisecond falls between that day and the next', () => {
      api().list({ limit: 50, from: '2026-12-09', to: '2026-12-10' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === BASE);
      expect(request.request.params.get('to')).toMatch(/T\d{2}:\d{2}:\d{2}\.999999Z$/);
      expect(request.request.params.get('from')).toMatch(/T\d{2}:\d{2}:\d{2}\.000Z$/);
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('gives the page it was sent', () => {
      let page: unknown;
      api()
        .list({ limit: 50 })
        .subscribe((answer) => (page = answer));

      http().expectOne((candidate) => candidate.url === BASE).flush({ items: [{ id: 5 }], olderCursor: 'old', newerCursor: null });

      expect(page).toEqual({ items: [{ id: 5 }], olderCursor: 'old', newerCursor: null });
    });
  });

  describe('an entry', () => {
    it('reads it by its id', () => {
      api().get(42).subscribe();

      const request = http().expectOne(`${BASE}/42`);
      expect(request.request.method).toBe('GET');
      request.flush({ id: 42 });
    });
  });

  describe('the history of a record', () => {
    it('reads it by the kind of record and its id, written so that they cannot change the path', () => {
      api().recordHistory('FinancialYear', '41').subscribe();
      http().expectOne(`${BASE}/records/FinancialYear/41`).flush([]);

      api().recordHistory('Odd/Name', 'a b').subscribe();
      http().expectOne(`${BASE}/records/Odd%2FName/a%20b`).flush([]);
    });

    it('is the plain list the server answers, oldest first, with the names of the properties each entry changed', () => {
      let answer: unknown;
      api()
        .recordHistory('User', '7')
        .subscribe((items) => (answer = items));

      http()
        .expectOne(`${BASE}/records/User/7`)
        .flush([
          { id: 1, changedProperties: [] },
          { id: 2, changedProperties: ['displayName', 'email'] },
        ]);

      expect(answer).toEqual([
        { id: 1, changedProperties: [] },
        { id: 2, changedProperties: ['displayName', 'email'] },
      ]);
    });
  });

  describe('what a person did', () => {
    it('asks for a page of it, with its limit and cursor, like the list', () => {
      api().userActivity(7, { limit: 25, before: 'abc' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === `${BASE}/users/7`);
      expect(request.request.method).toBe('GET');
      expect(request.request.params.keys().sort()).toEqual(['before', 'limit']);
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });

    it('asks for the newest page when it is given no cursor', () => {
      api().userActivity(7).subscribe();

      const request = http().expectOne((candidate) => candidate.url === `${BASE}/users/7`);
      expect(request.request.params.keys()).toEqual([]);
      request.flush({ items: [], olderCursor: null, newerCursor: null });
    });
  });

  describe('what the filters offer, and what is late', () => {
    it('reads the meta', () => {
      api().meta().subscribe();

      const request = http().expectOne(`${BASE}/meta`);
      expect(request.request.method).toBe('GET');
      request.flush({ activityTypes: ['Create'], modules: [], sections: [], entities: [], sourceServices: [] });
    });

    it('reads the sources: a plain list, a row for each service that has reported', () => {
      let answer: unknown;
      api()
        .sources()
        .subscribe((sources) => (answer = sources));

      http()
        .expectOne(`${BASE}/sources`)
        .flush([{ service: 'identity', pending: 3, parked: 0, oldestPendingSeconds: 420, lastEventAt: '2026-12-10T09:00:00Z', reportedAt: '2026-12-10T09:30:00Z', behind: true }]);

      expect(answer).toEqual([{ service: 'identity', pending: 3, parked: 0, oldestPendingSeconds: 420, lastEventAt: '2026-12-10T09:00:00Z', reportedAt: '2026-12-10T09:30:00Z', behind: true }]);
    });
  });
});

describe('toHttpParams', () => {
  it('leaves out a day that is not one, which the server would only refuse', () => {
    const params = toHttpParams({ from: 'soon', to: '2026-02-30', limit: 50 });

    expect(params.keys()).toEqual(['limit']);
  });

  it('turns numbers into text', () => {
    expect(toHttpParams({ limit: 50 }).get('limit')).toBe('50');
  });
});
