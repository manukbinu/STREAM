import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting, type TestRequest } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { problem } from '../../../testing/core';
import type { SignedInUser } from '../auth/auth-models';
import { AuthService } from '../auth/auth-service';
import type { ContextOptionsResponse, ContextRef, PeriodRef, WorkingContextResponse } from './working-context-api';
import { CONTEXT_STORAGE, WorkingContextStore, type ContextStorage } from './working-context-store';

const BASE = '/api/v1/me/working-context';

const ref = (id: number, code: string, name: string): ContextRef => ({ id, code, name });
const NORTHWIND = ref(1, 'NWT', 'Northwind Traders');
const CONTOSO = ref(2, 'CON', 'Contoso Ltd');
const HEAD_OFFICE = ref(11, 'HQ', 'Head office');
const LAGOS = ref(12, 'LOS', 'Lagos');
const ABUJA = ref(13, 'ABV', 'Abuja');

const USER: SignedInUser = { id: 1108, username: 'ada', displayName: 'Ada Lovelace', email: null, mustChangePassword: false };

const resolved = (
  company: ContextRef | null,
  branch: ContextRef | null,
  missing: WorkingContextResponse['missing'] = [],
  companies: readonly ContextRef[] = [NORTHWIND, CONTOSO],
): WorkingContextResponse => ({ current: { company, branch, financialYear: null, financialPeriod: null }, missing, companies });

const optionsOf = (company: ContextRef, branches: readonly ContextRef[]): ContextOptionsResponse => ({ company, branches, years: [], periods: [] });

// Years and periods, as the API writes them: a status is the name of its enum ("Open").
const FY2025 = ref(40, 'FY2025', '2025');
const FY2026 = ref(41, 'FY2026', '2026');
const FY2027 = ref(42, 'FY2027', '2027');
const period = (id: number, yearId: number, month: string, name: string, startDate: string, endDate: string, status: PeriodRef['status']): PeriodRef => ({
  id,
  yearId,
  code: month,
  name,
  startDate,
  endDate,
  status,
});
const NOV25 = period(49, 40, '2025-11', 'November 2025', '2025-11-01', '2025-11-30', 'Locked');
const DEC25 = period(50, 40, '2025-12', 'December 2025', '2025-12-01', '2025-12-31', 'Closed');
const JAN26 = period(51, 41, '2026-01', 'January 2026', '2026-01-01', '2026-01-31', 'Closed');
const MAR26 = period(53, 41, '2026-03', 'March 2026', '2026-03-01', '2026-03-31', 'Open');
const JUN26 = period(56, 41, '2026-06', 'June 2026', '2026-06-01', '2026-06-30', 'Open');
const DEC26 = period(62, 41, '2026-12', 'December 2026', '2026-12-01', '2026-12-31', 'Open');
const JAN27 = period(63, 42, '2027-01', 'January 2027', '2027-01-01', '2027-01-31', 'Draft');

const withPeriod = (
  company: ContextRef,
  branch: ContextRef | null,
  chosen: PeriodRef | null,
  year: ContextRef | null = null,
  missing: WorkingContextResponse['missing'] = [],
  companies: readonly ContextRef[] = [NORTHWIND, CONTOSO],
): WorkingContextResponse => ({ current: { company, branch, financialYear: year, financialPeriod: chosen }, missing, companies });

const withLists = (
  company: ContextRef,
  branches: readonly ContextRef[],
  years: readonly ContextRef[],
  periods: readonly PeriodRef[],
): ContextOptionsResponse => ({ company, branches, years, periods });

/** A tab's memory that the test can look into. */
function memory(initial: string | null = null): ContextStorage & { value: string | null } {
  const box = { value: initial };
  return {
    get value() {
      return box.value;
    },
    set value(next: string | null) {
      box.value = next;
    },
    read: () => box.value,
    write: (next) => {
      box.value = next;
    },
    clear: () => {
      box.value = null;
    },
  };
}

describe('WorkingContextStore', () => {
  const ready = signal(false);
  const user = signal<SignedInUser | null>(null);
  let tab: ReturnType<typeof memory>;

  beforeEach(() => {
    ready.set(false);
    user.set(null);
    tab = memory();
    vi.useFakeTimers({ toFake: ['Date'] });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { isReady: () => ready(), isAuthenticated: () => user() !== null, user: () => user() } },
        { provide: CONTEXT_STORAGE, useValue: tab },
      ],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(HttpTestingController).verify();
  });

  const http = () => TestBed.inject(HttpTestingController);

  /** The request the store makes next (it makes them one after the other, so each appears a moment after the one before it was answered). */
  async function next(path: string, query?: Record<string, string>): Promise<TestRequest> {
    let found!: TestRequest;
    await vi.waitFor(() => {
      found = http().expectOne((candidate) => candidate.url === `${BASE}${path}` && Object.entries(query ?? {}).every(([name, value]) => candidate.params.get(name) === value));
    });
    return found;
  }

  function signIn(): WorkingContextStore {
    const store = TestBed.inject(WorkingContextStore);
    TestBed.tick();
    user.set(USER);
    ready.set(true);
    TestBed.tick();
    return store;
  }

  /** Signs in and answers the three calls of an ordinary start: where the server says to work, and that company's branches. */
  async function startedIn(company: ContextRef, branch: ContextRef | null, branches: readonly ContextRef[]): Promise<WorkingContextStore> {
    const store = signIn();
    (await next('')).flush(resolved(company, branch));
    (await next('/options', { companyId: String(company.id) })).flush(optionsOf(company, branches));
    await vi.waitFor(() => expect(store.view().load).toBe('ready'));
    return store;
  }

  describe('starting', () => {
    it('does nothing until the person is signed in, and has no headers', () => {
      const store = TestBed.inject(WorkingContextStore);
      TestBed.tick();

      expect(store.view().load).toBe('loading');
      expect(store.headers()).toEqual({});
      http().expectNone(BASE);
    });

    it('resolves the context the server remembers and offers that company\'s branches', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE, LAGOS]);

      expect(store.view().companies.map((option) => option.label)).toEqual(['Northwind Traders', 'Contoso Ltd']);
      expect(store.view().branches.map((option) => option.label)).toEqual(['Head office', 'Lagos']);
      expect(store.view().selection).toEqual({ companyId: 1, branchId: 11, yearId: null, periodId: null });
      expect(store.view().missing).toEqual([]);
      expect(store.needsChoice()).toBe(false);
      expect(store.company()?.name).toBe('Northwind Traders');
      expect(store.branch()?.name).toBe('Head office');
    });

    it('says that it is still finding out, and when it knows, to a call that was made too early to name a company', async () => {
      const store = signIn();
      const waited = vi.fn();
      expect(store.resolving()).toBe(true);
      void store.resolved().then(waited);

      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      const options = await next('/options', { companyId: '1' });
      expect(waited).not.toHaveBeenCalled();
      options.flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));

      await vi.waitFor(() => expect(waited).toHaveBeenCalledOnce());
      expect(store.resolving()).toBe(false);
      expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11' });
    });

    it('waits for the load that took the place of the first, and never fails: what cannot be read is known too', async () => {
      const store = signIn();
      const first = await next('');
      const waited = vi.fn();
      void store.resolved().then(waited);
      void store.load();
      first.flush(resolved(NORTHWIND, HEAD_OFFICE));
      await new Promise((resolve) => setTimeout(resolve));
      expect(waited).not.toHaveBeenCalled();

      (await next('')).flush('no', { status: 503, statusText: 'Unavailable' });
      await vi.waitFor(() => expect(waited).toHaveBeenCalledOnce());
      expect(store.view().load).toBe('error');
    });

    it('waits for nothing while nobody is signed in', async () => {
      await expect(TestBed.inject(WorkingContextStore).resolved()).resolves.toBeUndefined();
    });

    it('sends the company and branch on a request, as the three headers the services check', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11' });
    });

    it('says there is no company yet when the person may use none', async () => {
      const store = signIn();
      (await next('')).flush(resolved(null, null, ['company'], []));
      await vi.waitFor(() => expect(store.view().load).toBe('empty'));

      expect(store.headers()).toEqual({});
      expect(store.needsChoice()).toBe(false);
    });

    it('asks the person to choose when the server could not', async () => {
      const store = signIn();
      (await next('')).flush(resolved(null, null, ['company']));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().missing).toEqual(['company']);
      expect(store.needsChoice()).toBe(true);
      expect(store.headers()).toEqual({});
    });

    it('asks for the branch when the company is clear and the branch is not', async () => {
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, null, ['branch']));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE, LAGOS]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().missing).toEqual(['branch']);
      expect(store.needsChoice()).toBe(true);
      expect(store.headers()).toEqual({ 'X-Company-Id': '1' });
    });

    it('takes the only branch when the server asked for one before it had arrived, and the list now has just that one', async () => {
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, null, ['branch']));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.branchId).toBe(11);
      expect(store.view().missing).toEqual([]);
      expect(store.needsChoice()).toBe(false);
      expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11' });
    });

    it('does not ask for a branch of a company that has none', async () => {
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, null, ['branch']));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, []));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().missing).toEqual([]);
      expect(store.needsChoice()).toBe(false);
      expect(store.headers()).toEqual({ 'X-Company-Id': '1' });
    });

    it('shows the error and tries again when the person asks', async () => {
      const store = signIn();
      (await next('')).flush(problem(503, 'server_error', 'The server is busy.'), { status: 503, statusText: 'Unavailable' });
      await vi.waitFor(() => expect(store.view().load).toBe('error'));
      expect(store.view().message).toBeTruthy();

      store.retry();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));
    });

    it('keeps the tab\'s memory while the application is still looking for a session to restore (a refresh must stay where it was)', () => {
      tab.value = JSON.stringify({ userId: 1108, companyId: 2, branchId: 21 });
      TestBed.inject(WorkingContextStore);

      TestBed.tick();

      expect(tab.value).not.toBeNull();
    });

    it('forgets everything at sign-out, this tab\'s memory included', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      expect(tab.value).not.toBeNull();

      ready.set(false);
      user.set(null);
      TestBed.tick();

      expect(store.view().load).toBe('loading');
      expect(store.view().companies).toEqual([]);
      expect(store.headers()).toEqual({});
      expect(tab.value).toBeNull();
    });
  });

  describe('this tab\'s own choice', () => {
    it('is remembered, so a refresh stays where the tab was', async () => {
      await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      expect(JSON.parse(tab.value ?? 'null')).toEqual({ userId: 1108, companyId: 1, branchId: 11, periodId: null });
    });

    it('wins over what the server remembers, while it is still allowed (two tabs can work in two companies)', async () => {
      tab.value = JSON.stringify({ userId: 1108, companyId: 2, branchId: 21 });
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '2' })).flush(optionsOf(CONTOSO, [ref(21, 'CMB', 'Cambridge')]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(2);
      expect(store.view().selection.branchId).toBe(21);
      expect(store.notice()).toBeNull();
    });

    it('is dropped, with a word to the person, when the company is no longer one they may use', async () => {
      tab.value = JSON.stringify({ userId: 1108, companyId: 9, branchId: 91 });
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(1);
      expect(store.notice()).toContain('reset');
    });

    it('is dropped when its branch is no longer one of the company\'s', async () => {
      tab.value = JSON.stringify({ userId: 1108, companyId: 1, branchId: 99 });
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      // The company's lists are asked for once: they serve the server's own resolution too.
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE, LAGOS]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.branchId).toBe(11);
      expect(store.notice()).not.toBeNull();
    });

    it('is never used for somebody else (a shared computer)', async () => {
      tab.value = JSON.stringify({ userId: 4242, companyId: 2, branchId: 21 });
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(1);
    });

    it('is ignored when the entry is damaged', async () => {
      tab.value = '{not json';
      const store = signIn();
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(1);
    });
  });

  describe('choosing', () => {
    it('moves to another company, asks the server which branch to work in, and shows what the server resolved', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE, LAGOS]);
      const before = store.key();

      const change = store.select('company', 2);
      expect(store.pending()).toBe(true);
      const put = await next('');
      expect(put.request.method).toBe('PUT');
      expect(put.request.body).toEqual({ companyId: 2 });
      put.flush(resolved(CONTOSO, ref(21, 'CMB', 'Cambridge')));
      (await next('/options', { companyId: '2' })).flush(optionsOf(CONTOSO, [ref(21, 'CMB', 'Cambridge')]));

      expect(await change).toEqual({ ok: true });
      expect(store.pending()).toBe(false);
      expect(store.view().selection.companyId).toBe(2);
      expect(store.view().selection.branchId).toBe(21);
      expect(store.view().branches.map((option) => option.label)).toEqual(['Cambridge']);
      expect(store.key()).not.toBe(before);
      expect(store.headers()).toEqual({ 'X-Company-Id': '2', 'X-Branch-Id': '21' });
      expect(JSON.parse(tab.value ?? 'null')).toEqual({ userId: 1108, companyId: 2, branchId: 21, periodId: null });
    });

    it('asks the person for the branch when the new company has several and none is remembered', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      const change = store.select('company', 2);
      (await next('')).flush(resolved(CONTOSO, null, ['branch']));
      (await next('/options', { companyId: '2' })).flush(optionsOf(CONTOSO, [ref(21, 'CMB', 'Cambridge'), ref(22, 'LDN', 'London')]));
      await change;

      expect(store.view().selection.branchId).toBeNull();
      expect(store.view().missing).toEqual(['branch']);
      expect(store.needsChoice()).toBe(true);
    });

    it('changes the branch inside the company, and tells the server which company it means', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE, LAGOS]);

      const change = store.select('branch', 12);
      const put = await next('');
      expect(put.request.body).toEqual({ companyId: 1, branchId: 12 });
      put.flush(resolved(NORTHWIND, LAGOS));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE, LAGOS]));
      await change;

      expect(store.view().selection.branchId).toBe(12);
      expect(store.branch()?.name).toBe('Lagos');
    });

    it('keeps the old context and says why when the server refuses the new one, and starts from what the server resolves', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      const change = store.select('company', 2);
      (await next('')).flush(problem(403, 'context.company_not_authorized', 'You cannot work in that company.'), { status: 403, statusText: 'Forbidden' });
      const outcome = await change;

      expect(outcome.ok).toBe(false);
      expect(outcome.ok === false && outcome.error.code).toBe('context.company_not_authorized');
      expect(store.view().selection.companyId).toBe(1);
      // A refusal of the context means this tab's idea of it is stale: it reads it again.
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
    });

    it('says again what is true when a choice fails, so that a header that shows the choice goes back (a new view, with the old selection)', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      const before = store.view();

      const change = store.select('company', 2);
      (await next('')).flush(problem(500, 'internal_error', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
      const outcome = await change;

      expect(outcome.ok).toBe(false);
      expect(store.view()).not.toBe(before);
      expect(store.view().selection).toEqual(before.selection);
      expect(store.pending()).toBe(false);
    });

    it('lets the last choice win when two are made quickly', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      const first = store.select('company', 2);
      const second = store.select('company', 1);
      const [firstPut, secondPut] = http().match((candidate) => candidate.url === BASE && candidate.method === 'PUT');
      expect(firstPut.request.body).toEqual({ companyId: 2 });
      expect(secondPut.request.body).toEqual({ companyId: 1 });

      // The second answer comes first and is the one shown; the first, late, is not used (and does not even ask for its branches).
      secondPut.flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await second;

      firstPut.flush(resolved(CONTOSO, ref(21, 'CMB', 'Cambridge')));
      expect(await first).toEqual({ ok: true });

      expect(store.view().selection.companyId).toBe(1);
      expect(store.pending()).toBe(false);
    });

    it('does nothing for no choice at all', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      expect(await store.select('company', null)).toEqual({ ok: true });
      expect(await store.select('year', null)).toEqual({ ok: true });
      expect(await store.select('period', null)).toEqual({ ok: true });
      http().expectNone(BASE);
    });

    it('does nothing for a year or a period while there is no company to choose them in', async () => {
      const store = signIn();
      (await next('')).flush(resolved(null, null, ['company']));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(await store.select('year', 5)).toEqual({ ok: true });
      expect(await store.select('period', 6)).toEqual({ ok: true });
      http().expectNone(BASE);
    });

    it('offers a company\'s branches without choosing it', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      const answer = store.optionsFor(2);
      (await next('/options', { companyId: '2' })).flush(optionsOf(CONTOSO, [ref(21, 'CMB', 'Cambridge')]));
      const result = await answer;

      expect(result.ok && result.branches.map((option) => option.label)).toEqual(['Cambridge']);
      expect(store.view().selection.companyId).toBe(1);
    });

    it('reports a company whose branches cannot be offered', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      const answer = store.optionsFor(9);
      (await next('/options', { companyId: '9' })).flush(problem(403, 'context.company_not_authorized', 'No.'), { status: 403, statusText: 'Forbidden' });

      expect((await answer).ok).toBe(false);
    });
  });

  describe('the financial year and period', () => {
    const ALL = [NOV25, DEC25, JAN26, MAR26, JUN26, DEC26, JAN27];

    /** Signs in, and answers with a person who works in June 2026, with every period of three years on offer. */
    async function startedInJune(): Promise<WorkingContextStore> {
      const store = signIn();
      (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
      (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));
      return store;
    }

    beforeEach(() => vi.setSystemTime(new Date(2026, 5, 15, 12)));

    describe('what the header shows', () => {
      it('is the year and the period the server resolved, and the period travels as the third header', async () => {
        const store = await startedInJune();

        expect(store.view().selection).toEqual({ companyId: 1, branchId: 11, yearId: 41, periodId: 56 });
        expect(store.year()?.name).toBe('2026');
        expect(store.period()?.name).toBe('June 2026');
        expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11', 'X-Financial-Period-Id': '56' });
        expect(store.key()).toBe('1/11/56');
        expect(store.needsChoice()).toBe(false);
      });

      it('reads a status however the server writes it, and says it in the application\'s own word', async () => {
        const store = await startedInJune();

        const statuses = store.view().periods.map((option) => [option.id, option.status]);
        expect(statuses).toEqual([[49, 'locked'], [50, 'closed'], [51, 'closed'], [53, 'open'], [56, 'open'], [62, 'open'], [63, 'draft']]);
        expect(store.period()?.status).toBe('open');
      });

      it('lists every period with its year and where it stands, a Draft one among them but not to be chosen', async () => {
        const store = await startedInJune();

        const march = store.view().periods.find((option) => option.id === 53);
        expect(march).toMatchObject({ label: 'March 2026', yearId: 41, status: 'open', description: 'Open · 2026-03' });
        expect(store.view().periods.find((option) => option.id === 49)?.description).toBe('Locked · 2025-11');
        expect(store.view().periods.find((option) => option.id === 63)).toMatchObject({ status: 'draft', disabled: true });
      });

      it('lists a year that has nothing to work in, with the reason, and not to be chosen', async () => {
        const store = await startedInJune();

        expect(store.view().years.map((option) => [option.label, option.disabled])).toEqual([['2025', false], ['2026', false], ['2027', true]]);
        expect(store.view().years.find((option) => option.label === '2027')?.description).toBe('FY2027 · no period to work in yet');
      });

      it('finds the year from the period when the server names only the period', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, null));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2025, FY2026], ALL));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection.yearId).toBe(41);
      });

      it('remembers the period in this tab, with the company and the branch', async () => {
        await startedInJune();

        expect(JSON.parse(tab.value ?? 'null')).toEqual({ userId: 1108, companyId: 1, branchId: 11, periodId: 56 });
      });

      it('has no year and no period for a company that has none, and asks for neither', async () => {
        const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

        expect(store.year()).toBeNull();
        expect(store.period()).toBeNull();
        expect(store.view().missing).toEqual([]);
        expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11' });
      });
    });

    describe('when there is no period yet', () => {
      it('asks for the period when it is the only thing the server could not settle', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, null, null, ['financialPeriod']));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], [JAN26, MAR26]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().missing).toEqual(['period']);
        expect(store.needsChoice()).toBe(true);
        expect(store.headers()).toEqual({ 'X-Company-Id': '1', 'X-Branch-Id': '11' });
      });

      it('asks for the period, rather than choosing one itself, even when the server did not say so', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, null));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], [JAN26, MAR26]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().missing).toEqual(['period']);
      });

      it('does not ask for what does not exist: no period to choose, nothing to ask', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, null, null, ['financialPeriod']));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], [period(70, 41, '2026-01', 'January 2026', '2026-01-01', '2026-01-31', 'Draft')]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().missing).toEqual([]);
        expect(store.needsChoice()).toBe(false);
      });

      it('asks for the branch and the period together when it has neither', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, null, null, null, ['branch', 'financialPeriod']));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2026], [JAN26, MAR26]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().missing).toEqual(['branch', 'period']);
      });
    });

    describe('choosing a period', () => {
      it('works in it: the server is told the company, the branch and the period, and the header shows what it resolved', async () => {
        const store = await startedInJune();

        const change = store.select('period', 53);
        const put = await next('');
        expect(put.request.method).toBe('PUT');
        expect(put.request.body).toEqual({ companyId: 1, branchId: 11, financialPeriodId: 53 });
        put.flush(withPeriod(NORTHWIND, HEAD_OFFICE, { ...MAR26, status: 'Open' }, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));

        expect(await change).toEqual({ ok: true });
        expect(store.view().selection).toEqual({ companyId: 1, branchId: 11, yearId: 41, periodId: 53 });
        expect(store.headers()['X-Financial-Period-Id']).toBe('53');
        expect(JSON.parse(tab.value ?? 'null').periodId).toBe(53);
      });

      it('can be a Closed or a Locked one, which is read and not written to', async () => {
        const store = await startedInJune();

        const change = store.select('period', 49);
        const put = await next('');
        expect(put.request.body).toEqual({ companyId: 1, branchId: 11, financialPeriodId: 49 });
        put.flush(withPeriod(NORTHWIND, HEAD_OFFICE, NOV25, FY2025));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
        await change;

        expect(store.period()?.status).toBe('locked');
        expect(store.view().selection.yearId).toBe(40);
      });

      it('keeps the old context and says why when the server will not have the period', async () => {
        const store = await startedInJune();

        const change = store.select('period', 63);
        (await next('')).flush(problem(422, 'context.period_unavailable', 'That period cannot be worked in.'), { status: 422, statusText: 'Unprocessable' });
        const outcome = await change;

        expect(outcome.ok === false && outcome.error.code).toBe('context.period_unavailable');
        expect(store.view().selection.periodId).toBe(56);
        // The tab's idea of the context may be stale: it reads it again.
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
      });

      it('stays in the period when only the branch changes: a period is the company\'s, not the branch\'s', async () => {
        const store = await startedInJune();

        const change = store.select('branch', 12);
        const put = await next('');
        expect(put.request.body).toEqual({ companyId: 1, branchId: 12, financialPeriodId: 56 });
        put.flush(withPeriod(NORTHWIND, LAGOS, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
        await change;

        expect(store.view().selection).toMatchObject({ branchId: 12, periodId: 56 });
      });

      it('leaves the period to the server when the company changes: it resolves the one last used there', async () => {
        const store = await startedInJune();

        const change = store.select('company', 2);
        const put = await next('');
        expect(put.request.body).toEqual({ companyId: 2 });
        put.flush(withPeriod(CONTOSO, ref(21, 'CMB', 'Cambridge'), null, null, ['financialPeriod']));
        (await next('/options', { companyId: '2' })).flush(withLists(CONTOSO, [ref(21, 'CMB', 'Cambridge')], [], []));
        await change;

        expect(store.view().selection).toEqual({ companyId: 2, branchId: 21, yearId: null, periodId: null });
        expect(store.view().missing).toEqual([]);
        expect(store.headers()).toEqual({ 'X-Company-Id': '2', 'X-Branch-Id': '21' });
      });
    });

    describe('choosing a year', () => {
      async function chooseYear(store: WorkingContextStore, yearId: number, resolvedTo: PeriodRef, year: ContextRef): Promise<{ readonly body: unknown }> {
        const change = store.select('year', yearId);
        const put = await next('');
        const body = put.request.body;
        put.flush(withPeriod(NORTHWIND, HEAD_OFFICE, resolvedTo, year));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
        await change;
        return { body };
      }

      it('proposes the open period of that year that contains today, and works in it', async () => {
        const store = await startedInJune();
        // Back in 2025 first (a Closed period there), so that choosing 2026 again is a change.
        await chooseYear(store, 40, DEC25, FY2025);

        const { body } = await chooseYear(store, 41, JUN26, FY2026);

        expect(body).toEqual({ companyId: 1, branchId: 11, financialPeriodId: 56 });
        expect(store.view().selection).toMatchObject({ yearId: 41, periodId: 56 });
      });

      it('proposes, for a year that is over, its latest period: closed and locked ones can be read', async () => {
        const store = await startedInJune();

        const { body } = await chooseYear(store, 40, DEC25, FY2025);

        expect(body).toEqual({ companyId: 1, branchId: 11, financialPeriodId: 50 });
        expect(store.period()).toMatchObject({ name: 'December 2025', status: 'closed' });
      });

      it('proposes, for a year that has not begun, its first open period', async () => {
        vi.setSystemTime(new Date(2025, 5, 15, 12));
        const store = await startedInJune();
        await chooseYear(store, 40, DEC25, FY2025);

        const { body } = await chooseYear(store, 41, MAR26, FY2026);

        expect(body).toEqual({ companyId: 1, branchId: 11, financialPeriodId: 53 });
      });

      it('says there is no period to propose for a year that has none to work in, and asks the server nothing', async () => {
        const store = await startedInJune();

        const outcome = await store.select('year', 42);

        expect(outcome.ok).toBe(false);
        expect(outcome.ok === false && outcome.error.code).toBe('context.year_without_period');
        expect(outcome.ok === false && outcome.error.message).toContain('no period');
        http().expectNone(BASE);
        expect(store.view().selection.periodId).toBe(56);
      });

      it('does nothing for the year the person is already in', async () => {
        const store = await startedInJune();

        expect(await store.select('year', 41)).toEqual({ ok: true });
        http().expectNone(BASE);
      });
    });

    describe('what this tab remembers', () => {
      it('is the period it was in, which wins over the one the server remembers while it can still be worked in', async () => {
        tab.value = JSON.stringify({ userId: 1108, companyId: 1, branchId: 11, periodId: 53 });
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], ALL));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection).toMatchObject({ yearId: 41, periodId: 53 });
        expect(store.notice()).toBeNull();
      });

      it('is dropped, with a word to the person, when the period can no longer be worked in: the server\'s own is taken', async () => {
        tab.value = JSON.stringify({ userId: 1108, companyId: 1, branchId: 11, periodId: 999 });
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], ALL));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection.periodId).toBe(56);
        expect(store.notice()).toContain('financial period');
      });

      it('is not a Draft: a period that has never been opened cannot be worked in', async () => {
        tab.value = JSON.stringify({ userId: 1108, companyId: 1, branchId: 11, periodId: 63 });
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026, FY2027], ALL));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection.periodId).toBe(56);
      });

      it('takes the server\'s period for an entry from before there were periods, with no word about it', async () => {
        tab.value = JSON.stringify({ userId: 1108, companyId: 1, branchId: 11 });
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], ALL));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection.periodId).toBe(56);
        expect(store.notice()).toBeNull();
      });

      it('asks for the period when the tab works in another company than the server last saw and has none remembered', async () => {
        tab.value = JSON.stringify({ userId: 1108, companyId: 2, branchId: 21 });
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '2' })).flush(withLists(CONTOSO, [ref(21, 'CMB', 'Cambridge')], [FY2026], [JAN26, MAR26]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        expect(store.view().selection).toMatchObject({ companyId: 2, branchId: 21, periodId: null });
        expect(store.view().missing).toEqual(['period']);
      });
    });

    describe('when a period is opened, closed or locked', () => {
      it('shows its new status in the header at once when the lists are read again, with nothing else moving', async () => {
        const store = await startedInJune();
        const key = store.key();
        const lists = store.view();

        const refreshed = store.refreshNow();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(
          withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL.map((candidate) => (candidate.id === 56 ? { ...candidate, status: 'Closed' as const } : candidate))),
        );
        await refreshed;

        expect(store.period()?.status).toBe('closed');
        expect(store.view()).not.toBe(lists);
        expect(store.key()).toBe(key);
        expect(store.view().selection).toEqual(lists.selection);
      });

      it('changes nothing, not even the view, when the lists are the same', async () => {
        const store = await startedInJune();
        const lists = store.view();

        const refreshed = store.refreshNow();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL));
        await refreshed;

        expect(store.view()).toBe(lists);
      });

      it('picks another when the period the person is in can no longer be worked in (it was switched off), and says so', async () => {
        const store = await startedInJune();

        const refreshed = store.refreshNow();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL.filter((candidate) => candidate.id !== 56)));
        // The context is resolved again from what the server says now.
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, MAR26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL.filter((candidate) => candidate.id !== 56)));
        await refreshed;
        await vi.waitFor(() => expect(store.view().selection.periodId).toBe(53));

        expect(store.notice()).toContain('financial period');
      });

      it('also notices it when the person\'s access is checked', async () => {
        const store = await startedInJune();

        void store.validate(true);
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL.filter((candidate) => candidate.id !== 56)));
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, MAR26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE, LAGOS], [FY2025, FY2026, FY2027], ALL.filter((candidate) => candidate.id !== 56)));
        await vi.waitFor(() => expect(store.view().selection.periodId).toBe(53));

        expect(store.notice()).toContain('financial period');
      });

      it('does not start over for a list that never had the period: that is the lists disagreeing with the server, and asking again would not help', async () => {
        const store = signIn();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], [JAN26]));
        await vi.waitFor(() => expect(store.view().load).toBe('ready'));

        const refreshed = store.refreshNow();
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, JUN26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], [JAN26, MAR26]));
        await refreshed;

        expect(store.view().selection.periodId).toBe(56);
        expect(store.notice()).toBeNull();
        http().expectNone(BASE);
      });
    });

    describe('when the server refuses the period', () => {
      it('reads the context again, and says which part is gone, when the period can no longer be worked in', async () => {
        const store = await startedInJune();

        // The server refuses it because it was switched off, so the lists no longer offer it.
        store.refused('context.period_unavailable');
        (await next('')).flush(withPeriod(NORTHWIND, HEAD_OFFICE, MAR26, FY2026));
        (await next('/options', { companyId: '1' })).flush(withLists(NORTHWIND, [HEAD_OFFICE], [FY2026], ALL.filter((candidate) => candidate.id !== 56)));
        await vi.waitFor(() => expect(store.view().selection.periodId).toBe(53));

        expect(store.notice()).toContain('financial period');
        expect(store.notice()).not.toContain('company');
      });

      it('asks the person to choose, instead of guessing, when a call needed a period and had none', async () => {
        const store = await startedInJune();
        const before = store.selectionRequests();

        store.refused('context.period_required');

        expect(store.selectionRequests()).toBe(before + 1);
        http().expectNone(BASE);
      });
    });

    describe('what the selection dialog is offered', () => {
      it('is a company\'s branches, years and periods, without choosing it', async () => {
        const store = await startedInJune();

        const answer = store.optionsFor(2);
        (await next('/options', { companyId: '2' })).flush(withLists(CONTOSO, [ref(21, 'CMB', 'Cambridge')], [FY2026, FY2027], [MAR26, JAN27]));
        const result = await answer;

        expect(result.ok && result.branches.map((option) => option.label)).toEqual(['Cambridge']);
        expect(result.ok && result.years.map((option) => [option.label, option.disabled])).toEqual([['2026', false], ['2027', true]]);
        expect(result.ok && result.periods.map((option) => [option.label, option.status, option.yearId])).toEqual([['March 2026', 'open', 41], ['January 2027', 'draft', 42]]);
        expect(store.view().selection.companyId).toBe(1);
      });
    });
  });

  describe('when the server says the context is wrong', () => {
    it('reads the context again, and tells the person, when a company or branch is no longer allowed', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      store.refused('context.branch_not_authorized');
      (await next('')).flush(resolved(NORTHWIND, null, ['branch']));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [LAGOS, ABUJA]));
      await vi.waitFor(() => expect(store.view().missing).toEqual(['branch']));

      expect(store.notice()).toContain('reset');
    });

    it('reads it once however many calls are refused together', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      store.refused('context.company_not_authorized');
      store.refused('context.company_not_authorized');
      store.refused('context.branch_not_authorized');

      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
      await vi.waitFor(() => expect(store.pending()).toBe(false));
    });

    it('asks the person to choose, instead of guessing, when a call needed a company or a branch and had none', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      const before = store.selectionRequests();

      store.refused('context.company_required');
      store.refused('context.branch_required');

      expect(store.selectionRequests()).toBe(before + 2);
      http().expectNone(BASE);
    });

    it('leaves every other refusal alone', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      store.refused('auth.permission_denied');
      store.refused('conflict.stale_record');

      expect(store.notice()).toBeNull();
      http().expectNone(BASE);
    });
  });

  describe('checking that the access has not changed', () => {
    it('does nothing for the first version it sees, or for the same one again', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      vi.setSystemTime(Date.now() + 60_000);

      store.observeAuthz(5);
      store.observeAuthz(5);

      http().expectNone(`${BASE}/options?companyId=1`);
    });

    it('starts again when access changes and there was no company to work in: a company may just have been added', async () => {
      const store = signIn();
      (await next('')).flush(resolved(null, null, ['company'], []));
      await vi.waitFor(() => expect(store.view().load).toBe('empty'));
      store.observeAuthz(5);

      store.observeAuthz(6);
      (await next('')).flush(resolved(NORTHWIND, null, [], [NORTHWIND]));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, []));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(1);
    });

    it('looks again when the version of the person\'s access changes, and keeps the context if it is still good', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      store.observeAuthz(5);
      vi.setSystemTime(Date.now() + 60_000);

      store.observeAuthz(6);
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE, LAGOS]));
      // The companies the person may choose are read again too: one has been added.
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE, [], [NORTHWIND, CONTOSO, ref(3, 'FAB', 'Fabrikam')]));
      await vi.waitFor(() => expect(store.view().branches.length).toBe(2));
      await vi.waitFor(() => expect(store.view().companies.length).toBe(3));

      expect(store.view().selection.branchId).toBe(11);
      expect(store.notice()).toBeNull();
    });

    it('starts over, with a word to the person, when the branch they were in is no longer theirs', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE, LAGOS]);
      store.observeAuthz(5);
      vi.setSystemTime(Date.now() + 60_000);

      store.observeAuthz(6);
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [LAGOS]));
      (await next('')).flush(resolved(NORTHWIND, LAGOS));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [LAGOS]));
      await vi.waitFor(() => expect(store.view().selection.branchId).toBe(12));

      expect(store.notice()).toContain('access changed');
    });

    it('starts over when the company can no longer be used at all', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      void store.validate(true);
      (await next('/options', { companyId: '1' })).flush(problem(403, 'context.company_not_authorized', 'No.'), { status: 403, statusText: 'Forbidden' });
      (await next('')).flush(resolved(CONTOSO, null, ['branch'], [CONTOSO]));
      (await next('/options', { companyId: '2' })).flush(optionsOf(CONTOSO, [ref(21, 'CMB', 'Cambridge'), ref(22, 'LDN', 'London')]));
      await vi.waitFor(() => expect(store.view().selection.companyId).toBe(2));

      expect(store.notice()).not.toBeNull();
    });

    it('does not look more than once in a short while unless it is forced', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      void store.validate();

      http().expectNone(`${BASE}/options?companyId=1`);
    });
  });

  describe('after a company or branch was added', () => {
    it('reads the lists again a few times while the change travels, and shows the company that arrived', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);
      vi.useFakeTimers({ toFake: ['Date', 'setTimeout'] });

      store.refreshSoon();
      vi.advanceTimersByTime(1_500);
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));

      vi.advanceTimersByTime(2_500);
      (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE, [], [NORTHWIND, CONTOSO, ref(3, 'FAB', 'Fabrikam')]));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE, LAGOS]));
      await vi.waitFor(() => expect(store.view().companies.map((option) => option.label)).toEqual(['Northwind Traders', 'Contoso Ltd', 'Fabrikam']));
      expect(store.view().branches).toHaveLength(2);
      expect(store.view().selection.companyId).toBe(1);

    });

    it('starts from what the server resolves when there was no company and one has now arrived', async () => {
      const store = signIn();
      (await next('')).flush(resolved(null, null, ['company'], []));
      await vi.waitFor(() => expect(store.view().load).toBe('empty'));
      vi.useFakeTimers({ toFake: ['Date', 'setTimeout'] });

      store.refreshSoon();
      vi.advanceTimersByTime(1_500);
      (await next('')).flush(resolved(NORTHWIND, null, [], [NORTHWIND]));
      (await next('')).flush(resolved(NORTHWIND, null, [], [NORTHWIND]));
      (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, []));
      await vi.waitFor(() => expect(store.view().load).toBe('ready'));

      expect(store.view().selection.companyId).toBe(1);
    });
  });

  it('can ask the person to choose, and counts the asking', () => {
    const store = TestBed.inject(WorkingContextStore);

    store.requestSelection();
    store.requestSelection();

    expect(store.selectionRequests()).toBe(2);
  });

  it('keeps a notice until it is dismissed', async () => {
    tab.value = JSON.stringify({ userId: 1108, companyId: 9, branchId: null });
    const store = signIn();
    (await next('')).flush(resolved(NORTHWIND, HEAD_OFFICE));
    (await next('/options', { companyId: '1' })).flush(optionsOf(NORTHWIND, [HEAD_OFFICE]));
    await vi.waitFor(() => expect(store.notice()).not.toBeNull());

    store.dismissNotice();

    expect(store.notice()).toBeNull();
  });
});
