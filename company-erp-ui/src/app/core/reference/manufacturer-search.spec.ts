import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import {
  MANUFACTURERS_AT_A_TIME,
  ManufacturerSearch,
  manufacturerLabel,
  manufacturerLookupOption,
  manufacturerSelectOption,
  type ManufacturerChoice,
} from './manufacturer-search';

const URL = '/api/v1/procurement/manufacturers/options';

const CARRIER: ManufacturerChoice = { id: 7, code: '29010420', name: 'NORTHWIND CONTROLS CORP.', countryCode: 'US' };
const LOCAL: ManufacturerChoice = { id: 8, code: null, name: 'Gulf Valves', countryCode: null };

describe('manufacturerLabel', () => {
  it('puts the ID before the name, with a dot between them', () => {
    expect(manufacturerLabel(CARRIER)).toBe('29010420 · NORTHWIND CONTROLS CORP.');
  });

  it('is the name alone for a manufacturer that has no ID', () => {
    expect(manufacturerLabel(LOCAL)).toBe('Gulf Valves');
    expect(manufacturerLabel({ code: '', name: 'Gulf Valves' })).toBe('Gulf Valves');
    expect(manufacturerLabel({ name: 'Gulf Valves' })).toBe('Gulf Valves');
  });
});

describe('the options a manufacturer becomes', () => {
  it('is a choice with its label, and its country under it', () => {
    expect(manufacturerSelectOption(CARRIER)).toEqual({ value: 7, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'US' });
    expect(manufacturerLookupOption(CARRIER)).toEqual({ value: 7, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'US' });
  });

  it('has no second line for a manufacturer with no country', () => {
    expect(manufacturerSelectOption(LOCAL)).toEqual({ value: 8, label: 'Gulf Valves' });
    expect('description' in manufacturerLookupOption(LOCAL)).toBe(false);
  });
});

describe('ManufacturerSearch', () => {
  let http: HttpTestingController;
  let search: ManufacturerSearch;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    search = TestBed.inject(ManufacturerSearch);
  });

  afterEach(() => http.verify());

  describe('search', () => {
    it('asks for what was typed, trimmed, and for at most fifty unless it says otherwise', () => {
      const found = vi.fn();
      search.search('  carrier ').subscribe(found);

      const request = http.expectOne((candidate) => candidate.url === URL);
      expect(request.request.method).toBe('GET');
      expect(request.request.params.get('search')).toBe('carrier');
      expect(request.request.params.get('take')).toBe(String(MANUFACTURERS_AT_A_TIME));
      expect(request.request.params.has('ids')).toBe(false);
      request.flush([CARRIER]);
      expect(found).toHaveBeenCalledWith([CARRIER]);
    });

    it('asks for no more than it is told to', () => {
      search.search('car', 10).subscribe();

      expect(http.expectOne((candidate) => candidate.url === URL).request.params.get('take')).toBe('10');
    });

    it('sends no search when nothing was typed, which is the first fifty by name', () => {
      search.search('   ').subscribe();

      const request = http.expectOne((candidate) => candidate.url === URL);
      expect(request.request.params.has('search')).toBe(false);
      expect(request.request.params.get('take')).toBe('50');
      request.flush([]);
    });

    it('is fifty at a time, which is what the server gives', () => {
      expect(MANUFACTURERS_AT_A_TIME).toBe(50);
    });
  });

  describe('byIds', () => {
    it('asks for these and no others, with no search and no limit of its own', () => {
      const found = vi.fn();
      search.byIds([7, 8]).subscribe(found);

      const request = http.expectOne((candidate) => candidate.url === URL);
      expect(request.request.params.get('ids')).toBe('7,8');
      expect(request.request.params.has('search')).toBe(false);
      expect(request.request.params.has('take')).toBe(false);
      request.flush([CARRIER, LOCAL]);
      expect(found).toHaveBeenCalledWith([CARRIER, LOCAL]);
    });

    it('names each id once', () => {
      search.byIds([7, 8, 7]).subscribe();

      expect(http.expectOne((candidate) => candidate.url === URL).request.params.get('ids')).toBe('7,8');
    });

    it('asks nothing for no ids', async () => {
      expect(await firstValueFrom(search.byIds([]))).toEqual([]);
      http.expectNone(URL);
    });

    it('asks in turns of fifty ids, and puts the answers together in the order of the ids', () => {
      const ids = Array.from({ length: 120 }, (_, index) => index + 1);
      const found = vi.fn();
      search.byIds(ids).subscribe(found);

      const requests = http.match((candidate) => candidate.url === URL);
      expect(requests.map((request) => request.request.params.get('ids')?.split(',').length)).toEqual([50, 50, 20]);
      requests[2].flush([{ ...LOCAL, id: 101 }]);
      requests[0].flush([{ ...CARRIER, id: 1 }]);
      requests[1].flush([{ ...CARRIER, id: 51 }]);

      expect(found).toHaveBeenCalledOnce();
      expect(found.mock.calls[0][0].map((choice: ManufacturerChoice) => choice.id)).toEqual([1, 51, 101]);
    });
  });

  describe('for the controls', () => {
    it('gives a lookup its options, labelled with the ID, from what the server found', async () => {
      const found = firstValueFrom(search.lookupSearch('car'));
      http.expectOne((candidate) => candidate.url === URL).flush([CARRIER, LOCAL]);

      expect(await found).toEqual([
        { value: 7, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'US' },
        { value: 8, label: 'Gulf Valves' },
      ]);
    });

    it('gives a multi-select its options in the same way', async () => {
      const found = firstValueFrom(search.selectSearch('car'));
      http.expectOne((candidate) => candidate.url === URL).flush([CARRIER]);

      expect(await found).toEqual([{ value: 7, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'US' }]);
    });

    it('names the one a lookup holds, by asking for it by its id', async () => {
      const found = firstValueFrom(search.lookupResolve(7));
      const request = http.expectOne((candidate) => candidate.url === URL);
      expect(request.request.params.get('ids')).toBe('7');
      request.flush([CARRIER]);

      expect(await found).toEqual({ value: 7, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'US' });
    });

    it('says there is none for an id the server does not know, so that the lookup shows the value itself', async () => {
      const found = firstValueFrom(search.lookupResolve(99));
      http.expectOne((candidate) => candidate.url === URL).flush([]);

      expect(await found).toBeNull();
    });
  });
});
