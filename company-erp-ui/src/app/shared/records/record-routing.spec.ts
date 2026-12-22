import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Router, type Params } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { vi } from 'vitest';
import { RecordModals, defineRecordModal, type RecordModalHandle, type RecordModalOptions, type RecordModalRequest } from './record-modal';
import { injectRecordRouting, type RecordRouting, type RecordRoutingOptions } from './record-routing';

interface Company {
  readonly id: number;
}

class CompanyForm {}

const definition = defineRecordModal<Company, Company>({
  component: CompanyForm,
  load: () => {
    throw new Error('The routing never loads: the service does.');
  },
  header: () => ({ title: 'Company' }),
});

/** A modal the routing opened: what it was asked for, and the means to finish it as the form or the person would. */
interface FakeModal {
  readonly request: RecordModalRequest;
  readonly options: RecordModalOptions;
  readonly handle: RecordModalHandle<Company>;
  readonly requestClose: ReturnType<typeof vi.fn<() => Promise<boolean>>>;
  readonly close: ReturnType<typeof vi.fn<() => void>>;
  finish(result?: Company): void;
}

describe('RecordRouting', () => {
  let query: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  let snapshot: { queryParamMap: ReturnType<typeof convertToParamMap> };
  const navigate = vi.fn<(commands: unknown[], extras?: unknown) => Promise<boolean>>(() => Promise.resolve(true));
  const back = vi.fn();
  let modalsOpened: FakeModal[];

  /** The address as the router would announce it: what the list is at, with these parameters on it. */
  function address(params: Params): void {
    const map = convertToParamMap(params);
    snapshot.queryParamMap = map;
    query.next(map);
  }

  /** What the router was last asked for, as the query parameters it would end up with. */
  const lastNavigation = () => navigate.mock.calls.at(-1)![1] as { queryParams: Params; queryParamsHandling: string; replaceUrl: boolean };

  beforeEach(() => {
    modalsOpened = [];
    navigate.mockClear();
    back.mockClear();
    query = new BehaviorSubject(convertToParamMap({}));
    snapshot = { queryParamMap: query.value };

    TestBed.configureTestingModule({
      providers: [
        { provide: Router, useValue: { navigate } },
        { provide: ActivatedRoute, useValue: { queryParamMap: query.asObservable(), get snapshot() { return snapshot; } } },
        { provide: Location, useValue: { back } },
        {
          provide: RecordModals,
          useValue: {
            open: (_definition: unknown, request: RecordModalRequest, options: RecordModalOptions) => {
              let finish!: (result?: Company) => void;
              const result = new Promise<Company | undefined>((resolve) => (finish = resolve));
              const requestClose = vi.fn(() => Promise.resolve(true));
              const close = vi.fn(() => finish(undefined));
              const handle: RecordModalHandle<Company> = { result, requestClose, close };
              modalsOpened.push({ request, options, handle, requestClose, close, finish });
              return handle;
            },
          },
        },
      ],
    });
  });

  function routing(options: RecordRoutingOptions<Company> = {}): RecordRouting<Company, Company> {
    return TestBed.runInInjectionContext(() => injectRecordRouting(definition, options));
  }

  /** Lets what the address caused finish: the routing follows it asynchronously. */
  const settle = () => new Promise<void>((resolve) => setTimeout(resolve));

  describe('opening from the address', () => {
    it('opens nothing for a list with no record in its address', async () => {
      routing();
      await settle();

      expect(modalsOpened).toEqual([]);
    });

    it('opens a record that the address names at the start (a link, a bookmark, a refresh)', async () => {
      address({ view: '5' });
      routing();
      await settle();

      expect(modalsOpened).toHaveLength(1);
      expect(modalsOpened[0].request).toEqual({ mode: 'view', id: 5 });
      expect(modalsOpened[0].options.injector).toBeDefined();
    });

    it('opens it for editing when the address says edit, which wins over view', async () => {
      address({ view: '5', edit: '5' });
      routing();
      await settle();

      expect(modalsOpened[0].request).toEqual({ mode: 'edit', id: 5 });
    });

    it.each([['abc'], ['0'], ['-3'], ['1.5'], [''], ['99999999999999999999'], ['5 6']])('ignores %j: not a record', async (value) => {
      address({ view: value });
      routing();
      await settle();

      expect(modalsOpened).toEqual([]);
    });

    it('opens a second time only for a different record or mode, not for the same address again', async () => {
      routing();
      address({ view: '5' });
      await settle();
      address({ view: '5', page: '2' });
      await settle();

      expect(modalsOpened).toHaveLength(1);
    });
  });

  describe('opening from the screen', () => {
    it('adds an address entry for a view, and leaves the rest of the address as it is', () => {
      routing().view(7);

      expect(navigate).toHaveBeenCalledTimes(1);
      expect(lastNavigation()).toMatchObject({ queryParams: { view: 7, edit: null }, queryParamsHandling: 'merge', replaceUrl: false });
    });

    it('adds an address entry for an edit', () => {
      routing().edit(7);

      expect(lastNavigation()).toMatchObject({ queryParams: { edit: 7, view: null }, queryParamsHandling: 'merge', replaceUrl: false });
    });

    it('has the modal follow the address, not the call', async () => {
      const records = routing();

      records.view(7);
      expect(modalsOpened).toEqual([]);

      address({ view: '7' });
      await settle();
      expect(modalsOpened[0].request).toEqual({ mode: 'view', id: 7 });
    });

    it('opens a new record with no address at all', async () => {
      routing().create();
      await settle();

      expect(modalsOpened[0].request).toEqual({ mode: 'create' });
      expect(navigate).not.toHaveBeenCalled();
    });

    it('does not open two new records', async () => {
      const records = routing();
      records.create();
      records.create();
      await settle();

      expect(modalsOpened).toHaveLength(1);
    });
  });

  describe('the record\'s own parameters', () => {
    const withTab = (): RecordRouting<Company, Company> => TestBed.runInInjectionContext(() => injectRecordRouting(definition, { parameters: ['tab'] }));

    it('are put in the address with the record', () => {
      withTab().edit(7, { tab: 'access' });

      expect(lastNavigation()).toMatchObject({ queryParams: { edit: 7, view: null, tab: 'access' }, queryParamsHandling: 'merge' });
    });

    it('are taken out with it when the record closes', async () => {
      withTab();
      address({ edit: '7', tab: 'access', page: '2' });
      await settle();
      navigate.mockClear();

      modalsOpened[0].finish();
      await settle();

      expect(lastNavigation()).toMatchObject({ queryParams: { view: null, edit: null, tab: null }, replaceUrl: true });
    });
  });

  describe('closing', () => {
    it('removes the entry it added, so the history is as it was', async () => {
      const records = routing();
      records.view(7);
      address({ view: '7' });
      await settle();

      modalsOpened[0].finish();
      await settle();

      expect(back).toHaveBeenCalledTimes(1);
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('takes the record out of the address in place, when a link opened it and there is no entry of ours', async () => {
      address({ edit: '7', page: '2' });
      routing();
      await settle();
      navigate.mockClear();

      modalsOpened[0].finish();
      await settle();

      expect(back).not.toHaveBeenCalled();
      expect(lastNavigation()).toMatchObject({ queryParams: { view: null, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
    });

    it('leaves the address alone when the record is already gone from it', async () => {
      routing();
      address({ view: '7' });
      await settle();
      address({});
      await settle();
      navigate.mockClear();

      modalsOpened[0].finish();
      await settle();

      expect(navigate).not.toHaveBeenCalled();
      expect(back).not.toHaveBeenCalled();
    });

    it('tells the screen of a record saved by Save and New, while the modal is still open', async () => {
      const onSaved = vi.fn();
      const onClosed = vi.fn();
      routing({ onSaved, onClosed }).create();

      modalsOpened[0].options.onSavedAndNew?.({ id: 1 });

      expect(onSaved).toHaveBeenCalledExactlyOnceWith({ id: 1 });
      expect(onClosed).not.toHaveBeenCalled();

      modalsOpened[0].finish(undefined);
      await settle();

      expect(onSaved).toHaveBeenCalledTimes(1);
    });

    it('tells the screen what was saved, and only when something was', async () => {
      const onSaved = vi.fn();
      const onClosed = vi.fn();
      routing({ onSaved, onClosed });
      address({ view: '1' });
      await settle();
      modalsOpened[0].finish({ id: 1 });
      await settle();

      expect(onSaved).toHaveBeenCalledExactlyOnceWith({ id: 1 });
      expect(onClosed).toHaveBeenCalledTimes(1);

      address({ edit: '2' });
      await settle();
      modalsOpened[1].finish();
      await settle();

      expect(onSaved).toHaveBeenCalledTimes(1);
      expect(onClosed).toHaveBeenCalledTimes(2);
    });

    it('leaves the address alone when a new record\'s modal closes', async () => {
      const records = routing();
      records.create();
      await settle();

      modalsOpened[0].finish({ id: 9 });
      await settle();

      expect(navigate).not.toHaveBeenCalled();
      expect(back).not.toHaveBeenCalled();
    });

    it('closes the modal when the screen goes away', async () => {
      address({ view: '5' });
      routing();
      await settle();

      // Destroying the injector the routing was made in is what a destroyed screen does.
      TestBed.resetTestingModule();

      expect(modalsOpened[0].close).toHaveBeenCalledTimes(1);
    });

    it('leaves the history alone when the screen goes away with a record open that it added an entry for: the person went somewhere else, and going back would undo it', async () => {
      const records = routing();
      records.view(7);
      address({ view: '7' });
      await settle();
      navigate.mockClear();

      // A link inside the record's window took the person to another page: the screen is gone, and its modal closes with it.
      TestBed.resetTestingModule();
      await settle();

      expect(modalsOpened[0].close).toHaveBeenCalledTimes(1);
      expect(back).not.toHaveBeenCalled();
      expect(navigate).not.toHaveBeenCalled();
    });

    it('leaves the address alone when the screen goes away with a record open that a link opened', async () => {
      address({ edit: '7', page: '2' });
      routing();
      await settle();
      navigate.mockClear();

      TestBed.resetTestingModule();
      await settle();

      expect(modalsOpened[0].close).toHaveBeenCalledTimes(1);
      expect(back).not.toHaveBeenCalled();
      expect(navigate).not.toHaveBeenCalled();
    });
  });

  describe('Back and forward', () => {
    it('closes the modal when the record leaves the address (the Back button), asking about unsaved work first', async () => {
      routing();
      address({ view: '5' });
      await settle();

      address({});
      await settle();

      expect(modalsOpened[0].requestClose).toHaveBeenCalledTimes(1);
    });

    it('puts the record back in the address when the person keeps their unsaved work', async () => {
      routing();
      address({ edit: '5' });
      await settle();
      modalsOpened[0].requestClose.mockResolvedValueOnce(false);

      address({});
      await settle();

      expect(lastNavigation()).toMatchObject({ queryParams: { edit: 5, view: null }, replaceUrl: true });
      expect(modalsOpened).toHaveLength(1);
    });

    it('does not close a new record\'s modal because the address has no record', async () => {
      const records = routing();
      records.create();
      await settle();

      address({ page: '2' });
      await settle();

      expect(modalsOpened[0].requestClose).not.toHaveBeenCalled();
    });

    it('closes one record and opens the next when the address moves to another', async () => {
      routing();
      address({ view: '5' });
      await settle();

      address({ view: '6' });
      await settle();

      expect(modalsOpened[0].requestClose).toHaveBeenCalledTimes(1);
      expect(modalsOpened).toHaveLength(2);
      expect(modalsOpened[1].request).toEqual({ mode: 'view', id: 6 });
    });

    it('leaves the address to the next record when the first one closes for it, whichever way the address got there', async () => {
      routing();
      address({ view: '5' });
      await settle();
      // As the real window does: a close that is agreed to also ends it.
      modalsOpened[0].requestClose.mockImplementationOnce(() => {
        modalsOpened[0].finish(undefined);
        return Promise.resolve(true);
      });
      navigate.mockClear();

      address({ view: '6' });
      await settle();

      expect(modalsOpened).toHaveLength(2);
      expect(modalsOpened[1].request).toEqual({ mode: 'view', id: 6 });
      expect(back).not.toHaveBeenCalled();
      expect(navigate).not.toHaveBeenCalled();
    });

    it('still takes the last record out of the address when it closes, after the address moved from one to another', async () => {
      const records = routing();
      records.view(5);
      address({ view: '5' });
      await settle();
      modalsOpened[0].requestClose.mockImplementationOnce(() => {
        modalsOpened[0].finish(undefined);
        return Promise.resolve(true);
      });
      records.view(6);
      expect(lastNavigation()).toMatchObject({ queryParams: { view: 6, edit: null }, replaceUrl: true });
      address({ view: '6' });
      await settle();
      expect(back).not.toHaveBeenCalled();

      modalsOpened[1].finish(undefined);
      await settle();

      expect(back).toHaveBeenCalledTimes(1);
    });

    it('stays on the record it has when the person will not leave it', async () => {
      routing();
      address({ edit: '5' });
      await settle();
      modalsOpened[0].requestClose.mockResolvedValueOnce(false);

      address({ edit: '6' });
      await settle();

      expect(modalsOpened).toHaveLength(1);
      expect(lastNavigation()).toMatchObject({ queryParams: { edit: 5, view: null } });
    });

    it('leaves the window of a new record for a record that a link in it names', async () => {
      const records = routing();
      records.create();
      modalsOpened[0].requestClose.mockImplementationOnce(() => {
        modalsOpened[0].finish(undefined);
        return Promise.resolve(true);
      });

      address({ view: '5' });
      await settle();

      expect(modalsOpened).toHaveLength(2);
      expect(modalsOpened[1].request).toEqual({ mode: 'view', id: 5 });
      expect(navigate).not.toHaveBeenCalled();
      expect(back).not.toHaveBeenCalled();
    });

    it('takes the record out of the address again when the person stays with the new one they are making, so that the same link works a second time', async () => {
      const records = routing();
      records.create();
      modalsOpened[0].requestClose.mockResolvedValueOnce(false);

      address({ view: '5', page: '2' });
      await settle();

      expect(modalsOpened).toHaveLength(1);
      expect(lastNavigation()).toMatchObject({ queryParams: { view: null, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
    });
  });

  describe('from a view to an edit', () => {
    it('replaces the entry (view becomes edit), and keeps the same modal as far as the address can tell', async () => {
      routing();
      address({ view: '5' });
      await settle();
      navigate.mockClear();

      modalsOpened[0].options.onModeChange?.('edit', 5);
      expect(lastNavigation()).toMatchObject({ queryParams: { view: null, edit: 5 }, replaceUrl: true });

      address({ edit: '5' });
      await settle();

      expect(modalsOpened).toHaveLength(1);
      expect(modalsOpened[0].requestClose).not.toHaveBeenCalled();
    });
  });
});
