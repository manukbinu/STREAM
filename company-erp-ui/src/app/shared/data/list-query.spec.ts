import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import { injectListQuery } from './list-query';
import { LAST_DELETED_FIRST, NEWEST_FIRST } from './sort';

@Component({ selector: 'erp-spec-newest-list', template: '' })
class NewestList {
  readonly query = injectListQuery({ defaultSort: NEWEST_FIRST, sortKeys: ['code', 'name', 'createdAt'] });
}

@Component({ selector: 'erp-spec-companies-list', template: '' })
class CompaniesList {
  readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'isActive'],
    filters: {
      status: { default: 'all', values: ['all', 'active', 'inactive', 'deleted'] },
      roleId: { numeric: true },
    },
  });
}

@Component({ selector: 'erp-spec-plain-list', template: '' })
class PlainList {
  readonly query = injectListQuery();
}

@Component({ selector: 'erp-spec-odd-sizes', template: '' })
class OddSizes {
  readonly query = injectListQuery({ pageSize: 30, pageSizes: [10, 50] });
}

describe('injectListQuery', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'companies', component: CompaniesList },
          { path: 'newest', component: NewestList },
          { path: 'plain', component: PlainList },
          { path: 'odd', component: OddSizes },
        ]),
      ],
    });
  });

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    const host = await harness.navigateByUrl(url, CompaniesList);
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
      at: async (other: string) => (await harness.navigateByUrl(other, CompaniesList)).query,
    };
  }

  describe('what it reads from the address', () => {
    it('is a list at its start when the address says nothing', async () => {
      const { query } = await open('/companies');

      expect(query.page()).toBe(1);
      expect(query.pageSize()).toBe(25);
      expect(query.sort()).toEqual({ by: 'name', direction: 'asc' });
      expect(query.search()).toBe('');
      expect(query.filters.status()).toBe('all');
      expect(query.filters.roleId()).toBe('');
      expect(query.activeFilterCount()).toBe(0);
      expect(query.pageSizes).toEqual([10, 25, 50, 100]);
    });

    it('reads every part of it', async () => {
      const { query } = await open('/companies?page=3&pageSize=50&sort=code:desc&q=acme%20ltd&status=active&roleId=7');

      expect(query.page()).toBe(3);
      expect(query.pageSize()).toBe(50);
      expect(query.sort()).toEqual({ by: 'code', direction: 'desc' });
      expect(query.search()).toBe('acme ltd');
      expect(query.filters.status()).toBe('active');
      expect(query.filters.roleId()).toBe('7');
    });

    it('asks the API for what the list shows: the page, the sort, the search and each filter that has a value', async () => {
      const { query, at } = await open('/companies');
      expect(query.params()).toEqual({ page: 1, pageSize: 25, sortBy: 'name', sortDirection: 'asc', status: 'all' });

      const narrowed = await at('/companies?page=2&sort=code:desc&q=acme&status=inactive&roleId=7');
      expect(narrowed.params()).toEqual({
        page: 2,
        pageSize: 25,
        sortBy: 'code',
        sortDirection: 'desc',
        search: 'acme',
        status: 'inactive',
        roleId: '7',
      });
    });

    it('counts the search and each filter that is not at its default', async () => {
      const { at } = await open('/companies');

      expect((await at('/companies?q=acme')).activeFilterCount()).toBe(1);
      expect((await at('/companies?status=active')).activeFilterCount()).toBe(1);
      expect((await at('/companies?q=acme&status=active&roleId=3')).activeFilterCount()).toBe(3);
      // Asking for the default is not narrowing anything.
      expect((await at('/companies?status=all&page=4&sort=code:desc&pageSize=10')).activeFilterCount()).toBe(0);
    });

    it.each([
      ['page=0', 'page', 1],
      ['page=-3', 'page', 1],
      ['page=2.5', 'page', 1],
      ['page=abc', 'page', 1],
      ['page=99999999999999999999', 'page', 1],
      ['page=', 'page', 1],
      ['pageSize=7', 'pageSize', 25],
      ['pageSize=abc', 'pageSize', 25],
      ['pageSize=0', 'pageSize', 25],
    ] as const)('takes a bad %s for the default, and says nothing', async (parameter, name, expected) => {
      const { query } = await open(`/companies?${parameter}`);

      expect(query[name]()).toBe(expected);
    });

    it.each(['oops', 'name', 'name:sideways', 'name:asc:extra', 'drop table:asc', ':asc', 'bogus:asc', '9lives:asc'])(
      'takes the sort "%s" for the default',
      async (sort) => {
        const { query } = await open(`/companies?sort=${encodeURIComponent(sort)}`);

        expect(query.sort()).toEqual({ by: 'name', direction: 'asc' });
      },
    );

    it('accepts the direction in capitals', async () => {
      const { query } = await open('/companies?sort=code:DESC');

      expect(query.sort()).toEqual({ by: 'code', direction: 'desc' });
    });

    it('takes a filter value the filter does not allow for its default', async () => {
      const { query } = await open('/companies?status=banana&roleId=12x');

      expect(query.filters.status()).toBe('all');
      expect(query.filters.roleId()).toBe('');
      expect(query.activeFilterCount()).toBe(0);
    });

    it('keeps the search to what the address can sensibly carry', async () => {
      const { query } = await open(`/companies?q=${'x'.repeat(500)}`);

      expect(query.search()).toHaveLength(200);
    });

    it('follows the address when it changes without it (Back, a link, another part of the page)', async () => {
      const { query, router } = await open('/companies?page=2');
      expect(query.page()).toBe(2);

      await router.navigateByUrl('/companies?page=5&q=late');

      expect(query.page()).toBe(5);
      expect(query.search()).toBe('late');
    });

    it('has no sort unless there is a default, and any plain name is a sort key unless the keys are listed', async () => {
      const harness = await RouterTestingHarness.create();
      const { query } = await harness.navigateByUrl('/plain?sort=anything:desc', PlainList);
      expect(query.sort()).toEqual({ by: 'anything', direction: 'desc' });

      await harness.navigateByUrl('/plain', PlainList);
      expect(query.sort()).toBeNull();
      expect(query.params()).toEqual({ page: 1, pageSize: 25 });
    });

    it('offers the default page size even when the sizes it lists do not include it', async () => {
      const harness = await RouterTestingHarness.create();
      const { query } = await harness.navigateByUrl('/odd', OddSizes);

      expect(query.pageSizes).toEqual([10, 30, 50]);
      expect(query.pageSize()).toBe(30);
    });
  });

  describe('what it writes to the address', () => {
    it('goes to a page, as a new entry of the history, and leaves the first page out', async () => {
      const { query, navigate, url } = await open('/companies');

      query.setPage(3);
      await vi.waitFor(() => expect(url()).toBe('/companies?page=3'));
      expect(navigate).toHaveBeenCalledTimes(1);
      expect(navigate.mock.calls[0][1]).toMatchObject({ queryParams: { page: '3' }, queryParamsHandling: 'merge', replaceUrl: false });
      expect(query.page()).toBe(3);

      query.setPage(1);
      await vi.waitFor(() => expect(url()).toBe('/companies'));
      expect(query.page()).toBe(1);
    });

    it.each([0, -1, 2.5, Number.NaN, Number.POSITIVE_INFINITY])('takes the page %s for the first', async (page) => {
      const { query, url } = await open('/companies?page=4');

      query.setPage(page);

      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('shows more or fewer rows from the first page, and leaves the default size out', async () => {
      const { query, url } = await open('/companies?page=4');

      query.setPageSize(50);
      await vi.waitFor(() => expect(url()).toBe('/companies?pageSize=50'));
      expect(query.pageSize()).toBe(50);
      expect(query.page()).toBe(1);

      query.setPageSize(25);
      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('takes a page size the list does not offer for the default', async () => {
      const { query, url } = await open('/companies?pageSize=50');

      query.setPageSize(7);

      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('sorts from the first page, and leaves the default sort out', async () => {
      const { query, url } = await open('/companies?page=3');

      query.setSort({ by: 'code', direction: 'desc' });
      await vi.waitFor(() => expect(url()).toBe('/companies?sort=code:desc'));
      expect(query.sort()).toEqual({ by: 'code', direction: 'desc' });

      query.setSort({ by: 'name', direction: 'asc' });
      await vi.waitFor(() => expect(url()).toBe('/companies'));
      expect(query.sort()).toEqual({ by: 'name', direction: 'asc' });
    });

    it('goes back to the default sort for none, and for a key the list cannot sort by', async () => {
      const { query, url } = await open('/companies?sort=code:desc');

      query.setSort(null);
      await vi.waitFor(() => expect(url()).toBe('/companies'));

      await TestBed.inject(Router).navigateByUrl('/companies?sort=code:asc');
      query.setSort({ by: 'bogus', direction: 'asc' });
      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('searches from the first page, trims the text, and replaces the entry of the history instead of adding one', async () => {
      const { query, navigate, url } = await open('/companies?page=3');

      query.setSearch('  acme ltd ');
      await vi.waitFor(() => expect(url()).toBe('/companies?q=acme ltd'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: true });
      expect(query.search()).toBe('acme ltd');
      expect(query.page()).toBe(1);

      query.setSearch('   ');
      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('sets a filter from the first page, as a new entry, and takes the default and a value that is not allowed out', async () => {
      const { query, navigate, url } = await open('/companies?page=3');

      query.setFilter('status', 'active');
      await vi.waitFor(() => expect(url()).toBe('/companies?status=active'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: false });
      expect(query.filters.status()).toBe('active');

      query.setFilter('status', 'all');
      await vi.waitFor(() => expect(url()).toBe('/companies'));

      await TestBed.inject(Router).navigateByUrl('/companies?status=deleted');
      query.setFilter('status', 'banana');
      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('sets an id filter, and clears it with null or something that is not an id', async () => {
      const { query, url } = await open('/companies');

      query.setFilter('roleId', '7');
      await vi.waitFor(() => expect(url()).toBe('/companies?roleId=7'));

      query.setFilter('roleId', null);
      await vi.waitFor(() => expect(url()).toBe('/companies'));

      query.setFilter('roleId', '7');
      await vi.waitFor(() => expect(url()).toBe('/companies?roleId=7'));
      query.setFilter('roleId', 'seven');
      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('puts the search and every filter back, and keeps the sort and the page size, which are not filters', async () => {
      const { query, url } = await open('/companies?page=3&pageSize=50&sort=code:desc&q=acme&status=active&roleId=7');

      query.clearFilters();

      await vi.waitFor(() => expect(url()).toBe('/companies?pageSize=50&sort=code:desc'));
      expect(query.activeFilterCount()).toBe(0);
    });

    it('leaves the parameters of the record modal, and any others, alone', async () => {
      const { query, url } = await open('/companies?view=5&utm=newsletter&page=2');

      query.setPage(3);
      await vi.waitFor(() => expect(url()).toBe('/companies?view=5&utm=newsletter&page=3'));

      query.setSearch('acme');
      await vi.waitFor(() => expect(url()).toBe('/companies?view=5&utm=newsletter&q=acme'));

      query.clearFilters();
      await vi.waitFor(() => expect(url()).toBe('/companies?view=5&utm=newsletter'));
    });

    it('keeps the fragment of the address', async () => {
      const { query, router } = await open('/companies#top');

      query.setPage(2);

      await vi.waitFor(() => expect(router.url).toBe('/companies?page=2#top'));
    });

    it('makes one navigation of several changes in the same breath, and what is said last wins', async () => {
      const { query, navigate, url } = await open('/companies?page=3');

      query.setFilter('status', 'active');
      query.setFilter('roleId', '4');
      query.setPage(2);

      await vi.waitFor(() => expect(url()).toBe('/companies?page=2&status=active&roleId=4'));
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('adds an entry to the history for a batch that has a page in it, whichever came first', async () => {
      const { query, navigate, url } = await open('/companies');

      query.setSearch('acme');
      query.setPage(2);
      await vi.waitFor(() => expect(url()).toBe('/companies?q=acme&page=2'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: false });

      query.setPage(3);
      query.setSearch('acme ltd');
      await vi.waitFor(() => expect(url()).toBe('/companies?q=acme ltd'));
      expect(navigate.mock.calls[1][1]).toMatchObject({ replaceUrl: false });
    });

    it('does not carry a batch over into the next one', async () => {
      const { query, navigate, url } = await open('/companies');

      query.setPage(2);
      await vi.waitFor(() => expect(url()).toBe('/companies?page=2'));
      query.setSearch('acme');
      await vi.waitFor(() => expect(url()).toBe('/companies?q=acme'));

      expect(navigate.mock.calls[1][1]).toMatchObject({ replaceUrl: true, queryParams: { q: 'acme', page: null } });
    });
  });

  describe('clampPage', () => {
    it('goes to the last page there is when the address asked for one beyond it, replacing the entry', async () => {
      const { query, navigate, url } = await open('/companies?page=9');

      query.clampPage(3);

      await vi.waitFor(() => expect(url()).toBe('/companies?page=3'));
      expect(navigate.mock.calls[0][1]).toMatchObject({ replaceUrl: true });
    });

    it('goes to the first page when there are no pages at all', async () => {
      const { query, url } = await open('/companies?page=2');

      query.clampPage(0);

      await vi.waitFor(() => expect(url()).toBe('/companies'));
    });

    it('does nothing for a page that exists, or for a number that is not a count', async () => {
      const { query, navigate } = await open('/companies?page=2');

      query.clampPage(3);
      query.clampPage(2);
      query.clampPage(Number.NaN);
      await Promise.resolve();

      expect(navigate).not.toHaveBeenCalled();
    });
  });

  describe('a list that opens newest first (docs/adr/0062)', () => {
    async function openNewest(url: string) {
      const harness = await RouterTestingHarness.create();
      const { query } = await harness.navigateByUrl(url, NewestList);
      const router = TestBed.inject(Router);
      return { query, url: () => decodeURIComponent(router.url) };
    }

    it('names the keys the server takes for the record made last and the one deleted last', () => {
      expect(NEWEST_FIRST).toEqual({ by: 'createdAt', direction: 'desc' });
      expect(LAST_DELETED_FIRST).toEqual({ by: 'deletedAt', direction: 'desc' });
    });

    it('asks for the record made last first while the address says nothing, and leaves that out of the address', async () => {
      const { query, url } = await openNewest('/newest');

      expect(query.sort()).toEqual({ by: 'createdAt', direction: 'desc' });
      expect(query.params()).toEqual({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc' });

      query.setSort(NEWEST_FIRST);
      await Promise.resolve();
      expect(url()).toBe('/newest');
    });

    it('sorts by a column when a person asks, and opens newest first again for none', async () => {
      const { query, url } = await openNewest('/newest');

      query.setSort({ by: 'code', direction: 'asc' });
      await vi.waitFor(() => expect(url()).toBe('/newest?sort=code:asc'));
      expect(query.params()).toMatchObject({ sortBy: 'code', sortDirection: 'asc' });

      query.setSort(null);
      await vi.waitFor(() => expect(url()).toBe('/newest'));
      expect(query.sort()).toEqual(NEWEST_FIRST);
    });

    it('asks for the oldest first when the address does', async () => {
      const { query } = await openNewest('/newest?sort=createdAt:asc');

      expect(query.sort()).toEqual({ by: 'createdAt', direction: 'asc' });
      expect(query.params()).toMatchObject({ sortBy: 'createdAt', sortDirection: 'asc' });
    });
  });

  it('refuses a filter that has a name the address needs for itself', () => {
    TestBed.runInInjectionContext(() => {
      expect(() => injectListQuery({ filters: { page: {} } })).toThrow(/cannot be called "page"/);
      expect(() => injectListQuery({ filters: { view: {} } })).toThrow(/cannot be called "view"/);
      expect(() => injectListQuery({ filters: { q: {} } })).toThrow(/cannot be called "q"/);
    });
  });
});
