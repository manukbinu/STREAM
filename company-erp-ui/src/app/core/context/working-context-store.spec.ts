import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting, type TestRequest } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { problem } from '../../../testing/core';
import type { SignedInUser } from '../auth/auth-models';
import { AuthService } from '../auth/auth-service';
import type { ContextOptionsResponse, ContextRef, WorkingContextResponse } from './working-context-api';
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

      expect(JSON.parse(tab.value ?? 'null')).toEqual({ userId: 1108, companyId: 1, branchId: 11 });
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
      expect(JSON.parse(tab.value ?? 'null')).toEqual({ userId: 1108, companyId: 2, branchId: 21 });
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

    it('does nothing for the financial year and period until they exist (Stage 5B), and for no choice at all', async () => {
      const store = await startedIn(NORTHWIND, HEAD_OFFICE, [HEAD_OFFICE]);

      expect(await store.select('year', 5)).toEqual({ ok: true });
      expect(await store.select('period', 6)).toEqual({ ok: true });
      expect(await store.select('company', null)).toEqual({ ok: true });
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
