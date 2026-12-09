import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { EMPTY_CONTEXT, WorkingContextStore, type ContextLevel, type ContextView } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { AsyncSubject } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { ContextCoordinator } from './context-coordinator';
import { ContextSelectionDialog } from './context-selection-dialog';

const ready = (missing: readonly ContextLevel[] = []): ContextView => ({
  load: 'ready',
  companies: [
    { id: 1, label: 'Northwind Traders' },
    { id: 2, label: 'Contoso Ltd' },
  ],
  branches: [
    { id: 11, label: 'Head office' },
    { id: 12, label: 'Lagos' },
  ],
  years: [],
  periods: [],
  selection: { companyId: 1, branchId: missing.includes('branch') ? null : 11, yearId: null, periodId: null },
  missing,
});

describe('ContextCoordinator', () => {
  const view = signal<ContextView>(EMPTY_CONTEXT);
  const key = signal('');
  const needsChoice = signal(false);
  const requests = signal(0);
  const notice = signal<string | null>(null);
  const company = signal<{ name: string } | null>(null);
  const branch = signal<{ name: string } | null>(null);
  const period = signal<{ name: string } | null>(null);
  const dismissNotice = vi.fn(() => notice.set(null));
  const closeAll = vi.fn();
  const navigate = vi.fn<(commands: unknown[], extras?: unknown) => Promise<boolean>>(() => Promise.resolve(true));
  const warning = vi.fn();
  let dialogs: AsyncSubject<unknown>[];
  const open = vi.fn();

  beforeEach(() => {
    view.set(EMPTY_CONTEXT);
    key.set('');
    needsChoice.set(false);
    requests.set(0);
    notice.set(null);
    company.set(null);
    branch.set(null);
    period.set(null);
    dismissNotice.mockClear();
    closeAll.mockClear();
    navigate.mockClear();
    warning.mockClear();
    dialogs = [];
    open.mockReset().mockImplementation(() => {
      const closed = new AsyncSubject<unknown>();
      dialogs.push(closed);
      return { closed: closed.asObservable() };
    });

    TestBed.configureTestingModule({
      providers: [
        { provide: WorkingContextStore, useValue: { view, key, needsChoice, selectionRequests: requests, notice, company, branch, period, dismissNotice } },
        { provide: ModalService, useValue: { open, closeAll } },
        { provide: Router, useValue: { navigate } },
        { provide: NotificationService, useValue: { warning } },
      ],
    });
  });

  /** The coordinator is made, and its effects have had their first run. */
  function start(): ContextCoordinator {
    const coordinator = TestBed.inject(ContextCoordinator);
    TestBed.tick();
    return coordinator;
  }

  const finish = (index: number, result?: boolean) => {
    dialogs[index].next(result);
    dialogs[index].complete();
  };

  describe('asking where the person works', () => {
    it('does not ask while nothing is missing', () => {
      start();

      expect(open).not.toHaveBeenCalled();
    });

    it('asks, once, when something is missing', () => {
      start();

      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(1);
      expect(open.mock.calls[0][0]).toBe(ContextSelectionDialog);
      expect(open.mock.calls[0][1]).toMatchObject({ title: 'Where are you working?', size: 'sm', closeOnBackdrop: false });
    });

    it('asks when something is missing from the very start', () => {
      view.set(ready(['company']));
      needsChoice.set(true);

      start();

      expect(open).toHaveBeenCalledTimes(1);
    });

    it('does not open a second dialog while one is open', async () => {
      const coordinator = start();
      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();

      void coordinator.openDialog();
      requests.set(1);
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(1);
    });

    it('does not ask again about the same gap after the person said "not now"', async () => {
      start();
      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();

      finish(0, undefined);
      await vi.waitFor(() => expect(dialogs[0]).toBeDefined());
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(1);
    });

    it('asks again when the gap is a different one', async () => {
      start();
      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();
      finish(0, undefined);
      await new Promise((resolve) => setTimeout(resolve));

      key.set('2//');
      view.set({ ...ready(['branch']), selection: { companyId: 2, branchId: null, yearId: null, periodId: null } });
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(2);
    });

    it('forgets the refusal once nothing is missing, so a later gap asks again', async () => {
      start();
      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();
      finish(0, undefined);
      await new Promise((resolve) => setTimeout(resolve));

      needsChoice.set(false);
      view.set(ready());
      TestBed.tick();
      needsChoice.set(true);
      view.set(ready(['branch']));
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(2);
    });

    it('asks when a screen asks, even about a gap the person said "not now" to', async () => {
      start();
      view.set(ready(['branch']));
      needsChoice.set(true);
      TestBed.tick();
      finish(0, undefined);
      await new Promise((resolve) => setTimeout(resolve));

      requests.set(1);
      TestBed.tick();

      expect(open).toHaveBeenCalledTimes(2);
    });
  });

  describe('telling the person', () => {
    it('says so once, in a toast, when the context was changed under them', () => {
      start();

      notice.set('Your access changed, so your working context was reset.');
      TestBed.tick();

      expect(warning).toHaveBeenCalledExactlyOnceWith('Your access changed, so your working context was reset.');
      expect(dismissNotice).toHaveBeenCalledTimes(1);
    });
  });

  describe('when the company, branch or period changes', () => {
    function work(inCompany: string, inBranch: string | null, theKey: string, inPeriod: string | null = null): void {
      company.set({ name: inCompany });
      branch.set(inBranch === null ? null : { name: inBranch });
      period.set(inPeriod === null ? null : { name: inPeriod });
      view.set(ready());
      key.set(theKey);
      TestBed.tick();
    }

    it('does nothing for the first context it sees: that is the start, not a change', () => {
      const coordinator = start();

      work('Northwind Traders', 'Head office', '1/11/');

      expect(closeAll).not.toHaveBeenCalled();
      expect(navigate).not.toHaveBeenCalled();
      expect(coordinator.announcement()).toBe('');
    });

    it('closes what was open, drops the record from the address and says where the person works now', () => {
      const coordinator = start();
      work('Northwind Traders', 'Head office', '1/11/');

      work('Contoso Ltd', 'Lagos', '2/12/');

      expect(closeAll).toHaveBeenCalledTimes(1);
      expect(navigate).toHaveBeenCalledWith([], { queryParams: { view: null, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
      expect(coordinator.announcement()).toBe('Now working in Contoso Ltd, Lagos.');
    });

    it('says the period too, when there is one: a change of period alone is a change as well', () => {
      const coordinator = start();
      work('Northwind Traders', 'Head office', '1/11/50', 'June 2026');
      expect(coordinator.announcement()).toBe('');

      work('Northwind Traders', 'Head office', '1/11/53', 'March 2026');

      expect(closeAll).toHaveBeenCalledTimes(1);
      expect(navigate).toHaveBeenCalledWith([], { queryParams: { view: null, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
      expect(coordinator.announcement()).toBe('Now working in Northwind Traders, Head office, March 2026.');
    });

    it('says the period of a company that has no branch', () => {
      const coordinator = start();
      work('Northwind Traders', null, '1//50', 'June 2026');

      work('Northwind Traders', null, '1//53', 'March 2026');

      expect(coordinator.announcement()).toBe('Now working in Northwind Traders, March 2026.');
    });

    it('names only the company while no branch is chosen', () => {
      const coordinator = start();
      work('Northwind Traders', 'Head office', '1/11/');

      work('Contoso Ltd', null, '2//');

      expect(coordinator.announcement()).toBe('Now working in Contoso Ltd.');
    });

    it('does nothing while the lists are still loading', () => {
      start();
      work('Northwind Traders', 'Head office', '1/11/');

      view.set({ ...EMPTY_CONTEXT, load: 'loading' });
      key.set('//');
      TestBed.tick();

      expect(closeAll).not.toHaveBeenCalled();
    });

    it('does not announce a key that did not change', () => {
      start();
      work('Northwind Traders', 'Head office', '1/11/');

      view.set(ready());
      TestBed.tick();

      expect(closeAll).not.toHaveBeenCalled();
    });
  });
});
