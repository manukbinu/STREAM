import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '../http/api-error';
import { ConfirmService, NotificationService } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import type { PagedResult } from './paged-result';
import { injectRecordList, type RecordList, type RecordListApi } from './record-list';

interface Row {
  readonly id: number;
  readonly name: string;
}

const page = (items: Row[], overrides: Partial<PagedResult<Row>> = {}): PagedResult<Row> => ({
  items,
  page: 1,
  pageSize: 25,
  totalCount: items.length,
  totalPages: 1,
  hasPrevious: false,
  hasNext: false,
  ...overrides,
});

describe('RecordList', () => {
  const params = signal<Readonly<Record<string, string | number>>>({ page: 1, pageSize: 25 });
  const scope = signal<string | null>('1');
  const clampPage = vi.fn();
  const list = vi.fn<RecordListApi<Row>['list']>();
  const activate = vi.fn(() => of(undefined));
  const deactivate = vi.fn(() => of(undefined));
  const remove = vi.fn(() => of(undefined));
  const restore = vi.fn(() => of(undefined));
  const ask = vi.fn<(options: unknown) => Promise<boolean>>();
  const toasts = { success: vi.fn(), error: vi.fn() };

  beforeEach(() => {
    params.set({ page: 1, pageSize: 25 });
    scope.set('1');
    clampPage.mockClear();
    list.mockReset().mockReturnValue(of(page([{ id: 1, name: 'Northwind' }, { id: 2, name: 'Contoso' }])));
    [activate, deactivate, remove, restore].forEach((call) => call.mockClear().mockReturnValue(of(undefined)));
    ask.mockReset().mockResolvedValue(true);
    toasts.success.mockClear();
    toasts.error.mockClear();
    TestBed.configureTestingModule({
      providers: [
        { provide: ConfirmService, useValue: { ask } },
        { provide: NotificationService, useValue: toasts },
      ],
    });
  });

  const make = (): RecordList<Row> =>
    TestBed.runInInjectionContext(() =>
      injectRecordList<Row>({
        api: { list, activate, deactivate, remove, restore },
        query: { params, clampPage },
        noun: 'company',
        nameOf: (row) => row.name,
        scope: () => scope(),
      }),
    );

  const loaded = async (records: RecordList<Row>) => {
    TestBed.tick();
    await vi.waitFor(() => expect(records.page()).not.toBeNull());
  };

  describe('loading', () => {
    it('asks the API for what the address says, and holds the rows and their number', async () => {
      params.set({ page: 2, pageSize: 10, search: 'north' });
      const records = make();
      await loaded(records);

      expect(list).toHaveBeenCalledExactlyOnceWith({ page: 2, pageSize: 10, search: 'north' });
      expect(records.rows().map((row) => row.name)).toEqual(['Northwind', 'Contoso']);
      expect(records.total()).toBe(2);
      expect(records.loading()).toBe(false);
      expect(records.error()).toBeNull();
    });

    it('loads again when the address changes, and keeps the rows it has until the new ones arrive', async () => {
      const records = make();
      await loaded(records);
      const next = new Subject<PagedResult<Row>>();
      list.mockReturnValue(next);

      params.set({ page: 2, pageSize: 25 });
      TestBed.tick();

      await vi.waitFor(() => expect(records.loading()).toBe(true));
      expect(records.rows()).toHaveLength(2);

      next.next(page([{ id: 3, name: 'Fabrikam' }]));
      next.complete();
      await vi.waitFor(() => expect(records.rows().map((row) => row.name)).toEqual(['Fabrikam']));
    });

    it('does not show the rows of another company under this one while the new ones load', async () => {
      const records = make();
      await loaded(records);
      list.mockReturnValue(new Subject<PagedResult<Row>>());

      scope.set('2');
      TestBed.tick();

      expect(records.rows()).toEqual([]);
      expect(records.page()).toBeNull();
    });

    it('fetches nothing while there is nothing to list yet', async () => {
      scope.set(null);
      const records = make();
      TestBed.tick();
      await Promise.resolve();

      expect(list).not.toHaveBeenCalled();
      expect(records.rows()).toEqual([]);
      expect(records.loading()).toBe(false);
    });

    it('says why when the rows cannot be had', async () => {
      list.mockReturnValue(throwError(() => new ApiError(403, 'auth.permission_denied', 'You do not have permission to do this.')));
      const records = make();
      TestBed.tick();

      await vi.waitFor(() => expect(records.error()).not.toBeNull());
      expect(records.error()?.message).toBe('You do not have permission to do this.');
      expect(records.rows()).toEqual([]);
    });

    it('moves to the last page there is when the address asks for one that is gone', async () => {
      list.mockReturnValue(of(page([], { page: 5, totalPages: 3, totalCount: 60 })));
      const records = make();
      await loaded(records);

      expect(clampPage).toHaveBeenCalledWith(3);
    });

    it('fetches the current page again when asked', async () => {
      const records = make();
      await loaded(records);

      records.reload();
      TestBed.tick();

      await vi.waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    });
  });

  describe('commands', () => {
    const northwind: Row = { id: 1, name: 'Northwind' };

    it('asks before it switches something off, and does nothing when the person says no', async () => {
      ask.mockResolvedValue(false);
      const records = make();
      await loaded(records);

      const done = await records.run('deactivate', northwind);

      expect(done).toBe(false);
      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Deactivate company?', confirmLabel: 'Deactivate', cancelLabel: 'Cancel' }));
      expect(deactivate).not.toHaveBeenCalled();
      expect(toasts.success).not.toHaveBeenCalled();
    });

    it('switches it off when the person agrees, says so, and loads the list again', async () => {
      const records = make();
      await loaded(records);

      const done = await records.run('deactivate', northwind);
      TestBed.tick();

      expect(done).toBe(true);
      expect(deactivate).toHaveBeenCalledExactlyOnceWith(1);
      expect(toasts.success).toHaveBeenCalledExactlyOnceWith('Northwind switched off.');
      await vi.waitFor(() => expect(list).toHaveBeenCalledTimes(2));
      expect(records.busy()).toBeNull();
    });

    it('asks, with a warning, before it deletes', async () => {
      const records = make();
      await loaded(records);

      await records.run('delete', northwind);

      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Delete company?', tone: 'danger', message: expect.stringContaining('bring it back') }));
      expect(remove).toHaveBeenCalledExactlyOnceWith(1);
      expect(toasts.success).toHaveBeenCalledWith('Northwind deleted.');
    });

    it.each([
      ['activate', activate, 'switched on'],
      ['restore', restore, 'restored'],
    ] as const)('does %s at once, without asking', async (command, call, words) => {
      const records = make();
      await loaded(records);

      await records.run(command, northwind);

      expect(ask).not.toHaveBeenCalled();
      expect(call).toHaveBeenCalledExactlyOnceWith(1);
      expect(toasts.success).toHaveBeenCalledWith(`Northwind ${words}.`);
    });

    it('tells the person what the server said when it refuses, and changes nothing', async () => {
      remove.mockReturnValue(throwError(() => new ApiError(409, 'company.has_branches', 'Delete its branches first.')));
      const records = make();
      await loaded(records);

      const done = await records.run('delete', northwind);

      expect(done).toBe(false);
      expect(toasts.error).toHaveBeenCalledExactlyOnceWith('Delete its branches first.');
      expect(toasts.success).not.toHaveBeenCalled();
      expect(records.busy()).toBeNull();
      expect(list).toHaveBeenCalledTimes(1);
    });

    it('tells whoever asked that something changed, and only when it did', async () => {
      const changed = vi.fn();
      const records = TestBed.runInInjectionContext(() =>
        injectRecordList<Row>({ api: { list, activate, deactivate, remove, restore }, query: { params, clampPage }, noun: 'company', nameOf: (row) => row.name, changed }),
      );
      await loaded(records);

      await records.run('activate', northwind);
      expect(changed).toHaveBeenCalledTimes(1);

      remove.mockReturnValue(throwError(() => new ApiError(409, 'company.has_branches', 'Delete its branches first.')));
      await records.run('delete', northwind);
      expect(changed).toHaveBeenCalledTimes(1);
    });

    it('says which record it is working on, so its row can be switched off', async () => {
      const gate = new Subject<undefined>();
      activate.mockReturnValue(gate);
      const records = make();
      await loaded(records);

      const running = records.run('activate', northwind);
      expect(records.busy()).toBe(1);

      gate.next(undefined);
      gate.complete();
      await running;
      expect(records.busy()).toBeNull();
    });
  });
});
