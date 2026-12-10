import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import { injectKeysetQuery } from './keyset-query';

@Component({ selector: 'erp-spec-activity-list', template: '' })
class ActivityList {
  readonly query = injectKeysetQuery({
    filters: {
      userId: { numeric: true },
      module: {},
      from: { date: true, group: 'dates' },
      to: { date: true, group: 'dates' },
      source: { default: 'all', values: ['all', 'identity', 'administration'] },
    },
    lists: { activityType: { values: ['Create', 'Update', 'Delete', 'Login'], max: 3 } },
  });
}

@Component({ selector: 'erp-spec-plain-list', template: '' })
class PlainList {
  readonly query = injectKeysetQuery();
}

@Component({ selector: 'erp-spec-odd-sizes', template: '' })
class OddSizes {
  readonly query = injectKeysetQuery({ pageSize: 30, pageSizes: [10, 50] });
}

describe('injectKeysetQuery', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'log', component: ActivityList },
          { path: 'plain', component: PlainList },
          { path: 'odd', component: OddSizes },
        ]),
      ],
    });
  });

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    const host = await harness.navigateByUrl(url, ActivityList);
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate');
    return {
      harness,
      host,
      query: host.query,
      router,
      navigate,
      url: () => decodeURIComponent(router.url),
      /** The same list at another address (a person following a link): what its query reads. */
      at: async (other: string) => (await harness.navigateByUrl(other, ActivityList)).query,
    };
  }

  describe('what it reads from the address', () => {
    it('is a list at its start when the address says nothing: the newest page', async () => {
      const { query } = await open('/log');

      expect(query.pageSize()).toBe(50);
      expect(query.search()).toBe('');
      expect(query.cursor()).toBeNull();
      expect(query.filters.userId()).toBe('');
      expect(query.filters.source()).toBe('all');
      expect(query.lists.activityType()).toEqual([]);
      expect(query.activeFilterCount()).toBe(0);
      expect(query.pageSizes).toEqual([25, 50, 100, 200]);
    });

    it('reads every part of it', async () => {
      const { query } = await open('/log?before=abc123&pageSize=100&q=ada%20l&userId=7&module=Administration&from=2026-12-01&to=2026-12-31&source=identity&activityType=Create&activityType=Update');

      expect(query.cursor()).toEqual({ direction: 'before', value: 'abc123' });
      expect(query.pageSize()).toBe(100);
      expect(query.search()).toBe('ada l');
      expect(query.filters.userId()).toBe('7');
      expect(query.filters.module()).toBe('Administration');
      expect(query.filters.from()).toBe('2026-12-01');
      expect(query.filters.to()).toBe('2026-12-31');
      expect(query.filters.source()).toBe('identity');
      expect(query.lists.activityType()).toEqual(['Create', 'Update']);
    });

    it('asks the API for what the list shows: the limit, the cursor, the search, each filter that has a value, and the list filters as arrays', async () => {
      const { query, at } = await open('/log');
      expect(query.params()).toEqual({ limit: 50, source: 'all' });

      const narrowed = await at('/log?after=xyz&pageSize=25&q=ada&userId=7&from=2026-12-01&activityType=Delete&activityType=Create');
      expect(narrowed.params()).toEqual({ limit: 25, after: 'xyz', search: 'ada', userId: '7', from: '2026-12-01', source: 'all', activityType: ['Delete', 'Create'] });
    });

    it('counts the search, each filter that is not at its default, and each list that holds something, and a group of filters as one', async () => {
      const { at } = await open('/log');

      expect((await at('/log?q=ada')).activeFilterCount()).toBe(1);
      expect((await at('/log?userId=7&module=Administration')).activeFilterCount()).toBe(2);
      expect((await at('/log?from=2026-12-01')).activeFilterCount()).toBe(1);
      expect((await at('/log?from=2026-12-01&to=2026-12-31')).activeFilterCount()).toBe(1);
      expect((await at('/log?activityType=Create&activityType=Update')).activeFilterCount()).toBe(1);
      expect((await at('/log?q=ada&userId=7&from=2026-12-01&to=2026-12-31&activityType=Create')).activeFilterCount()).toBe(4);
      // Asking for the default is not narrowing anything, and neither is moving along the list.
      expect((await at('/log?source=all&before=abc&pageSize=100')).activeFilterCount()).toBe(0);
    });

    it.each([
      ['pageSize=7', 50],
      ['pageSize=abc', 50],
      ['pageSize=0', 50],
      ['pageSize=', 50],
    ])('takes a bad %s for the default', async (parameter, expected) => {
      const { query } = await open(`/log?${parameter}`);

      expect(query.pageSize()).toBe(expected);
    });

    it('takes a filter value the filter does not allow for its default', async () => {
      const { query } = await open('/log?userId=12x&from=2026-02-30&to=soon&source=banana');

      expect(query.filters.userId()).toBe('');
      expect(query.filters.from()).toBe('');
      expect(query.filters.to()).toBe('');
      expect(query.filters.source()).toBe('all');
      expect(query.activeFilterCount()).toBe(0);
    });

    it('keeps only the values of a list filter that it allows, once each, and no more of them than it holds', async () => {
      const { query } = await open('/log?activityType=Create&activityType=Bogus&activityType=Create&activityType=Update&activityType=Delete&activityType=Login');

      expect(query.lists.activityType()).toEqual(['Create', 'Update', 'Delete']);
    });

    it('takes a list filter that holds nothing it allows for nothing', async () => {
      const { query } = await open('/log?activityType=Bogus&activityType=');

      expect(query.lists.activityType()).toEqual([]);
      expect(query.params()).toEqual({ limit: 50, source: 'all' });
    });

    it('keeps the search to what the address can sensibly carry', async () => {
      const { query } = await open(`/log?q=${'x'.repeat(500)}`);

      expect(query.search()).toHaveLength(200);
    });

    it.each(['before=abc def', 'before=' + 'x'.repeat(600), 'after=ab\u0001c'])('takes the cursor in %s for the newest page', async (parameter) => {
      const { query } = await open(`/log?${encodeURI(parameter)}`);

      expect(query.cursor()).toBeNull();
    });

    it('takes an address with both a before and an after for the newest page: it is nonsense, not a place', async () => {
      const { query } = await open('/log?before=abc&after=xyz');

      expect(query.cursor()).toBeNull();
      expect(query.params()).toEqual({ limit: 50, source: 'all' });
    });

    it('reads a cursor that is made of what a cursor is made of: letters, digits, dashes, underscores and the padding', async () => {
      const { query } = await open('/log?after=MjAyNi0xMi0xMF9pZC00Mj==');

      expect(query.cursor()).toEqual({ direction: 'after', value: 'MjAyNi0xMi0xMF9pZC00Mj==' });
    });

    it('follows the address when it changes without it (Back, a link, another part of the page)', async () => {
      const { query, router } = await open('/log?before=abc');
      expect(query.cursor()).toEqual({ direction: 'before', value: 'abc' });

      await router.navigateByUrl('/log?after=zzz&q=late');

      expect(query.cursor()).toEqual({ direction: 'after', value: 'zzz' });
      expect(query.search()).toBe('late');
    });

    it('has no filters unless it is given some, and offers the default page size even when the sizes it lists do not include it', async () => {
      const harness = await RouterTestingHarness.create();
      const { query } = await harness.navigateByUrl('/plain?x=1', PlainList);
      expect(query.params()).toEqual({ limit: 50 });

      const { query: odd } = await harness.navigateByUrl('/odd', OddSizes);
      expect(odd.pageSizes).toEqual([10, 30, 50]);
      expect(odd.pageSize()).toBe(30);
    });
  });

  describe('what it writes to the address', () => {
    it('goes to an older page, as a new entry of the history, and takes the newer cursor out of the way', async () => {
      const { query, navigate, url } = await open('/log?after=old');

      query.older('abc123');
      await vi.waitFor(() => expect(url()).toBe('/log?before=abc123'));
      expect(navigate).toHaveBeenCalledTimes(1);
      expect(navigate.mock.calls[0][1]).toMatchObject({ queryParamsHandling: 'merge', replaceUrl: false });
      expect(query.cursor()).toEqual({ direction: 'before', value: 'abc123' });
    });

    it('goes to a newer page the same way, and to the newest by taking the cursor out', async () => {
      const { query, url } = await open('/log?before=abc');

      query.newer('xyz');
      await vi.waitFor(() => expect(url()).toBe('/log?after=xyz'));

      query.newest();
      await vi.waitFor(() => expect(url()).toBe('/log'));
      expect(query.cursor()).toBeNull();
    });

    it('goes to the newest page in place of the entry it is on, when it is putting itself right and not going anywhere', async () => {
      const { query, navigate, url } = await open('/log?before=garbage');

      query.newest(true);

      await vi.waitFor(() => expect(url()).toBe('/log'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: true });
    });

    it('does not go to a cursor that is not one', async () => {
      const { query, url } = await open('/log?before=abc');

      query.older('has a space');
      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('shows more or fewer rows from the newest page, and leaves the default size out', async () => {
      const { query, url } = await open('/log?before=abc');

      query.setPageSize(100);
      await vi.waitFor(() => expect(url()).toBe('/log?pageSize=100'));
      expect(query.pageSize()).toBe(100);
      expect(query.cursor()).toBeNull();

      query.setPageSize(50);
      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('takes a page size the list does not offer for the default', async () => {
      const { query, url } = await open('/log?pageSize=100');

      query.setPageSize(7);

      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('searches from the newest page, trims the text, and replaces the entry of the history instead of adding one', async () => {
      const { query, navigate, url } = await open('/log?before=abc');

      query.setSearch('  ada l ');
      await vi.waitFor(() => expect(url()).toBe('/log?q=ada l'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: true });
      expect(query.search()).toBe('ada l');
      expect(query.cursor()).toBeNull();

      query.setSearch('   ');
      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('sets a filter from the newest page, as a new entry, and takes the default and a value that is not allowed out', async () => {
      const { query, navigate, url } = await open('/log?before=abc');

      query.setFilter('userId', '7');
      await vi.waitFor(() => expect(url()).toBe('/log?userId=7'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: false });
      expect(query.filters.userId()).toBe('7');

      query.setFilter('userId', null);
      await vi.waitFor(() => expect(url()).toBe('/log'));

      await TestBed.inject(Router).navigateByUrl('/log?source=identity');
      query.setFilter('source', 'all');
      await vi.waitFor(() => expect(url()).toBe('/log'));

      await TestBed.inject(Router).navigateByUrl('/log?userId=7');
      query.setFilter('userId', 'seven');
      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('sets the two ends of a range of days in one navigation', async () => {
      const { query, navigate, url } = await open('/log');

      query.setFilter('from', '2026-12-01');
      query.setFilter('to', '2026-12-31');

      await vi.waitFor(() => expect(url()).toBe('/log?from=2026-12-01&to=2026-12-31'));
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('sets what a list filter holds, repeated in the address, and takes it out with nothing', async () => {
      const { query, url } = await open('/log?before=abc');

      query.setList('activityType', ['Create', 'Update']);
      await vi.waitFor(() => expect(url()).toBe('/log?activityType=Create&activityType=Update'));
      expect(query.lists.activityType()).toEqual(['Create', 'Update']);

      query.setList('activityType', []);
      await vi.waitFor(() => expect(url()).toBe('/log'));

      await TestBed.inject(Router).navigateByUrl('/log?activityType=Create');
      query.setList('activityType', ['Bogus']);
      await vi.waitFor(() => expect(url()).toBe('/log'));
    });

    it('puts the search and every filter back, and keeps the page size, which is not a filter', async () => {
      const { query, url } = await open('/log?before=abc&pageSize=100&q=ada&userId=7&from=2026-12-01&activityType=Create');

      query.clearFilters();

      await vi.waitFor(() => expect(url()).toBe('/log?pageSize=100'));
      expect(query.activeFilterCount()).toBe(0);
    });

    it('leaves the parameters of the record modal, and any others, alone', async () => {
      const { query, url } = await open('/log?view=5&utm=newsletter&before=abc');

      query.older('def');
      await vi.waitFor(() => expect(url()).toBe('/log?view=5&utm=newsletter&before=def'));

      query.setSearch('ada');
      await vi.waitFor(() => expect(url()).toBe('/log?view=5&utm=newsletter&q=ada'));

      query.clearFilters();
      await vi.waitFor(() => expect(url()).toBe('/log?view=5&utm=newsletter'));
    });

    it('keeps the fragment of the address', async () => {
      const { query, router } = await open('/log#top');

      query.older('abc');

      await vi.waitFor(() => expect(router.url).toBe('/log?before=abc#top'));
    });

    it('makes one navigation of several changes in the same breath, and what is said last wins', async () => {
      const { query, navigate, url } = await open('/log?before=abc');

      query.setFilter('userId', '4');
      query.setList('activityType', ['Login']);
      query.older('zzz');

      await vi.waitFor(() => expect(url()).toBe('/log?before=zzz&userId=4&activityType=Login'));
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('adds an entry to the history for a batch that moves along, whichever came first', async () => {
      const { query, navigate, url } = await open('/log');

      query.setSearch('ada');
      query.older('abc');
      await vi.waitFor(() => expect(url()).toBe('/log?q=ada&before=abc'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: false });
    });

    it('does not carry a batch over into the next one', async () => {
      const { query, navigate, url } = await open('/log');

      query.older('abc');
      await vi.waitFor(() => expect(url()).toBe('/log?before=abc'));
      query.setSearch('ada');
      await vi.waitFor(() => expect(url()).toBe('/log?q=ada'));

      expect(navigate.mock.calls[1][1]).toMatchObject({ replaceUrl: true, queryParams: { q: 'ada', before: null, after: null } });
    });
  });

  it('refuses a filter that has a name the address needs for itself, and two filters with one name', () => {
    TestBed.runInInjectionContext(() => {
      expect(() => injectKeysetQuery({ filters: { before: {} } })).toThrow(/cannot be called "before"/);
      expect(() => injectKeysetQuery({ filters: { view: {} } })).toThrow(/cannot be called "view"/);
      expect(() => injectKeysetQuery({ lists: { q: {} } })).toThrow(/cannot be called "q"/);
      expect(() => injectKeysetQuery({ filters: { kind: {} }, lists: { kind: {} } })).toThrow(/Two filters of a list are called "kind"/);
    });
  });
});
