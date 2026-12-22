import { DOCUMENT } from '@angular/common';
import { DestroyRef, InjectionToken, Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { ApiError } from '../http/api-error';
import { ErpHeaders } from '../http/api-paths';
import {
  NO_SELECTION,
  type ContextLevel,
  type ContextOption,
  type ContextSelection,
  type ContextView,
  type PeriodOption,
} from './context-models';
import { isSelectable, proposePeriod, todayOf } from './period-proposal';
import { periodStatusPresentation, readPeriodStatus } from './period-status';
import {
  WorkingContextApi,
  type ContextOptionsResponse,
  type ContextRef,
  type PeriodRef,
} from './working-context-api';

/** Where this browser tab keeps its own choice, so that a refresh stays where it was and a second tab can work somewhere else. */
export interface ContextStorage {
  read(): string | null;
  write(value: string): void;
  clear(): void;
}

/** The tab's own memory: `sessionStorage` is private to a tab, and gone when it closes. A browser that refuses it gets a store that forgets. */
export const CONTEXT_STORAGE = new InjectionToken<ContextStorage>('CONTEXT_STORAGE', {
  factory: () => {
    const window = inject(DOCUMENT).defaultView;
    const key = 'erp.context';
    const store = (): Storage | null => {
      try {
        return window?.sessionStorage ?? null;
      } catch {
        return null;
      }
    };
    return {
      read: () => {
        try {
          return store()?.getItem(key) ?? null;
        } catch {
          return null;
        }
      },
      write: (value) => {
        try {
          store()?.setItem(key, value);
        } catch {
          // Storage is full or refused: the tab simply does not remember.
        }
      },
      clear: () => {
        try {
          store()?.removeItem(key);
        } catch {
          // Nothing to clear.
        }
      },
    };
  },
});

/** What a choice made by the person came to. A failure is a value, so a dialog can show it beside its fields. */
export type ContextChangeResult = { readonly ok: true } | { readonly ok: false; readonly error: ApiError };

interface State {
  readonly load: ContextView['load'];
  readonly message?: string;
  readonly companies: readonly ContextRef[];
  readonly branches: readonly ContextRef[];
  readonly years: readonly ContextRef[];
  readonly periods: readonly PeriodRef[];
  readonly selection: ContextSelection;
  readonly missing: readonly ContextLevel[];
}

const INITIAL: State = { load: 'loading', companies: [], branches: [], years: [], periods: [], selection: NO_SELECTION, missing: [] };

const toOption = (ref: ContextRef): ContextOption => ({ id: ref.id, label: ref.name, description: ref.code });

/** A year can be chosen when there is a period of it to work in: choosing a year chooses one of its periods. */
const toYearOption = (ref: ContextRef, periods: readonly PeriodRef[]): ContextOption => {
  const available = periods.some((period) => period.yearId === ref.id && isSelectable(period));
  return { ...toOption(ref), description: available ? ref.code : `${ref.code} · no period to work in yet`, disabled: !available };
};

/** What a period says in the list: where it is in its life cycle, and its code. A Draft one is listed but cannot be chosen. */
const toPeriodOption = (ref: PeriodRef): PeriodOption => {
  const status = readPeriodStatus(ref.status);
  return { id: ref.id, label: ref.name, description: `${periodStatusPresentation(status).label} · ${ref.code}`, disabled: status === 'draft', status, yearId: ref.yearId };
};

/** The API writes a status as the name of its enum ("Open"); from here on the application's own spelling ("open") is the one in use. */
const normalizePeriod = (ref: PeriodRef): PeriodRef => ({ ...ref, status: readPeriodStatus(ref.status) });

const normalizeOptions = (options: ContextOptionsResponse): ContextOptionsResponse => ({ ...options, periods: options.periods.map(normalizePeriod) });

/** The API names the missing parts `company`, `branch` and `financialPeriod`; the bar's levels are `company`, `branch`, `year`, `period`. */
const toLevel = (part: string): ContextLevel => (part === 'financialPeriod' ? 'period' : (part as ContextLevel));

/** When the lists are read again after a company or branch was added or changed: while the change travels to Identity and back. */
const REFRESH_DELAYS_MS: readonly number[] = [1_500, 4_000, 9_000];

const sameRefs = (a: readonly ContextRef[], b: readonly ContextRef[]): boolean =>
  a.length === b.length && a.every((ref, index) => ref.id === b[index].id && ref.name === b[index].name && ref.code === b[index].code);

/** Periods are the same when what the header shows of them is: their names, their year and where they are in their life cycle. */
const samePeriods = (a: readonly PeriodRef[], b: readonly PeriodRef[]): boolean =>
  sameRefs(a, b) && a.every((period, index) => period.yearId === b[index].yearId && period.status === b[index].status && period.startDate === b[index].startDate && period.endDate === b[index].endDate);

/** The period to propose for each year, by the year's id: what choosing a year works in, so that a list of years can say which have one. */
const proposalsOf = (years: readonly ContextRef[], periods: readonly PeriodRef[], today: string): Readonly<Record<number, number>> => {
  const proposals: Record<number, number> = {};
  for (const year of years) {
    const proposal = proposePeriod(periods, today, year.id);
    if (proposal !== null) {
      proposals[year.id] = proposal.id;
    }
  }
  return proposals;
};

const COMPANY_OR_BRANCH_GONE = 'The company or branch you were working in is no longer available to you, so your working context was reset.';
const PERIOD_GONE = 'The financial period you were working in can no longer be worked in, so another was chosen.';

/** What the server says to a call that did not name the company, the branch or the period it is about: nothing was done. */
export const CONTEXT_NOT_NAMED: ReadonlySet<string> = new Set(['context.company_required', 'context.branch_required', 'context.period_required']);

/** Re-reads at most this often when the tab comes back to the front or a response says access changed: a check, not a poll. */
const MIN_VALIDATE_INTERVAL_MS = 15_000;

/**
 * The working context of this browser tab (docs/adr/0016): the company, branch and financial period the person is working in. It is
 * chosen in the header, travels with every request as three headers (the interceptor asks `headers()`), and is validated by every
 * service. This store owns the lists the header offers and the choice, and keeps three promises:
 *
 *  - **Per tab.** The choice lives in this tab (and its `sessionStorage`), so two tabs can work in two companies. What the server
 *    remembers per person is where a new tab or the next sign-in starts.
 *  - **Never trusted.** Every change is sent to the server, which answers with the context it resolved; the header shows that, not
 *    what was clicked. A choice that is no longer valid (access removed, company switched off) falls back to what the server resolves.
 *  - **Never a silent default.** What cannot be resolved is `missing`, and the person is asked (see `needsChoice`).
 *
 * It knows the four levels. The year is found from the period (a period has one year), so what is chosen and sent is the company, the branch
 * and the period; choosing a year proposes one of its periods, and what the server resolves is what is shown.
 */
@Service()
export class WorkingContextStore {
  private readonly api = inject(WorkingContextApi);
  private readonly auth = inject(AuthService);
  private readonly storage = inject(CONTEXT_STORAGE);
  private readonly document = inject(DOCUMENT);

  private readonly state = signal<State>(INITIAL);
  private readonly pendingState = signal(false);
  private readonly noticeState = signal<string | null>(null);
  private readonly requests = signal(0);

  /** Bumped by every load and every change: an answer that comes back for an older one is dropped. */
  private generation = 0;
  /** The load that is under way, or the last one there was. */
  private loading: Promise<void> = Promise.resolve();
  private validatedAt = 0;
  /** The newest version of the person's permissions a response has shown; a different one means their access may have changed. */
  private authzVersion: number | null = null;
  private recovering = false;
  /** The person was signed in at some point in this store's life: only then does leaving mean "signed out" and clear the tab's memory. */
  private wasSignedIn = false;

  /** What the header draws. */
  readonly view = computed<ContextView>(() => {
    const state = this.state();
    return {
      load: state.load,
      message: state.message,
      companies: state.companies.map(toOption),
      branches: state.branches.map(toOption),
      years: state.years.map((year) => toYearOption(year, state.periods)),
      // Every period of the company, each with its year: the header lists the ones of the year that is chosen.
      periods: state.periods.map(toPeriodOption),
      selection: state.selection,
      missing: state.missing,
      proposals: proposalsOf(state.years, state.periods, todayOf(new Date())),
    };
  });

  readonly selection = computed(() => this.state().selection);

  /**
   * Changes whenever the company or branch does. A list reads it inside its request, so it loads again for the new context; nothing else
   * should need to know that the context moved.
   */
  readonly key = computed(() => {
    const { companyId, branchId, periodId } = this.state().selection;
    return `${companyId ?? ''}/${branchId ?? ''}/${periodId ?? ''}`;
  });

  /** The company the person is working in, if one is chosen. */
  readonly company = computed(() => {
    const { companyId } = this.state().selection;
    return this.state().companies.find((candidate) => candidate.id === companyId) ?? null;
  });

  readonly branch = computed(() => {
    const { branchId } = this.state().selection;
    return this.state().branches.find((candidate) => candidate.id === branchId) ?? null;
  });

  /** The financial year the person is working in (the year of the period they chose), if there is one. */
  readonly year = computed(() => {
    const { yearId } = this.state().selection;
    return this.state().years.find((candidate) => candidate.id === yearId) ?? null;
  });

  /** The financial period the person is working in, with its dates and where it is in its life cycle (`status`: `open`, `closed`, ...). */
  readonly period = computed(() => {
    const { periodId } = this.state().selection;
    return this.state().periods.find((candidate) => candidate.id === periodId) ?? null;
  });

  /** Something the person has to choose before most screens can work. */
  readonly needsChoice = computed(() => this.state().load === 'ready' && this.state().missing.length > 0);

  /** It is still being looked up where the person works, so a call that is made now cannot name the company it is about (see `resolved`). */
  readonly resolving = computed(() => this.state().load === 'loading');

  /** A change is on its way to the server. */
  readonly pending = this.pendingState.asReadonly();

  /** Why the context changed under the person (access removed, a company switched off); shown once, then cleared with `dismissNotice`. */
  readonly notice = this.noticeState.asReadonly();

  /** Counts the times something asked the person to choose (a screen that needs a company, say); the shell opens the dialog on each. */
  readonly selectionRequests = this.requests.asReadonly();

  constructor() {
    effect(() => {
      if (this.auth.isReady()) {
        untracked(() => {
          this.wasSignedIn = true;
          void this.load();
        });
      } else {
        // While the application is still looking for a session to restore, the tab's memory is what a refresh needs: it is only forgotten when
        // a person who was signed in is not any more. (A forced password change keeps it too: that person is still here.)
        untracked(() => this.reset(this.wasSignedIn && !this.auth.isAuthenticated()));
      }
    });

    // A tab that has been in the background may have missed a change of the person's access: look again when it comes back.
    const document = this.document;
    const onVisible = () => {
      if (document.visibilityState === 'visible') {
        void this.validate();
      }
    };
    document.addEventListener('visibilitychange', onVisible);
    inject(DestroyRef).onDestroy(() => document.removeEventListener('visibilitychange', onVisible));
  }

  /** The headers that carry the context on a request: `X-Company-Id`, `X-Branch-Id`, `X-Financial-Period-Id`, for what is chosen. */
  headers(): Readonly<Record<string, string>> {
    const { companyId, branchId, periodId } = this.state().selection;
    const headers: Record<string, string> = {};
    if (companyId !== null) {
      headers[ErpHeaders.companyId] = String(companyId);
    }
    if (branchId !== null) {
      headers[ErpHeaders.branchId] = String(branchId);
    }
    if (periodId !== null) {
      headers[ErpHeaders.financialPeriodId] = String(periodId);
    }
    return headers;
  }

  /**
   * A response carried the version of the person's permissions. A different one from the last means their companies or branches may have
   * changed, so this tab's context is checked again (the check is rate limited, so a burst of responses costs one call).
   */
  observeAuthz(version: number): void {
    const changed = this.authzVersion !== null && this.authzVersion !== version;
    this.authzVersion = version;
    if (!changed) {
      return;
    }

    // With no company to check, a change may be exactly what was waited for: the first company that was just added, or access that was just given.
    const { load, selection } = this.state();
    if (load === 'empty' || (load === 'ready' && selection.companyId === null)) {
      void this.load();
    } else {
      void this.validate(true);
    }
  }

  /**
   * The server refused a request because of the context it carried (`context.*`). A missing company, branch or period is a question for the
   * person; a company, branch or period that is not allowed any more means this tab holds a stale context, so it is resolved again.
   */
  refused(code: string): void {
    if (!code.startsWith('context.') || this.state().load === 'loading' || this.recovering) {
      return;
    }

    if (CONTEXT_NOT_NAMED.has(code)) {
      this.requestSelection();
      return;
    }

    this.recovering = true;
    this.noticeState.set(code === 'context.period_unavailable' ? PERIOD_GONE : COMPANY_OR_BRANCH_GONE);
    void this.load().finally(() => {
      this.recovering = false;
    });
  }

  /**
   * The lists the header offers may have changed (a company or branch was just added, switched off or deleted, or a year or period was opened,
   * closed or locked). A company or branch reaches Identity, and the person's scope, through the outbox within a few seconds, so the lists are read
   * again a few times as the change travels, and not more than that.
   */
  refreshSoon(): void {
    const window = this.document.defaultView;
    if (window === null) {
      return;
    }
    for (const delay of REFRESH_DELAYS_MS) {
      window.setTimeout(() => void this.refreshLists(), delay);
    }
  }

  /**
   * Reads the lists the header offers again now. A year or period lives in Administration, which also answers for the lists, so a change to one
   * (it was closed, say) is there at once and the header's chip can say so without waiting for `refreshSoon`.
   */
  refreshNow(): Promise<void> {
    return this.refreshLists();
  }

  /** Asks the person to choose: a screen that needs a company or a branch and has none calls this instead of showing a broken page. */
  requestSelection(): void {
    this.requests.update((count) => count + 1);
  }

  dismissNotice(): void {
    this.noticeState.set(null);
  }

  /** Reads what the server remembers (and what this tab remembers), and resolves the context. Called after sign-in, and to start over. */
  load(): Promise<void> {
    this.loading = this.resolveContext();
    return this.loading;
  }

  /** Waits until it has been found out where the person works, or that it cannot be: until no load is under way. It never fails; `selection` says what came of it. */
  async resolved(): Promise<void> {
    let seen: Promise<void> | null = null;
    while (this.loading !== seen) {
      seen = this.loading;
      await seen;
    }
  }

  private async resolveContext(): Promise<void> {
    const user = this.auth.user();
    if (!this.auth.isReady() || user === null) {
      return;
    }

    const generation = ++this.generation;
    this.state.update((state) => (state.load === 'ready' ? state : { ...INITIAL, load: 'loading' }));

    try {
      const server = await firstValueFrom(this.api.current());
      if (generation !== this.generation) {
        return;
      }

      if (server.companies.length === 0) {
        this.storage.clear();
        this.state.set({ ...INITIAL, load: 'empty' });
        return;
      }

      // This tab's own choice wins over what the server remembers, if it is still good: that is what makes a refresh stay where it was.
      let company = server.current.company;
      let branch = server.current.branch;
      let period: PeriodRef | null = server.current.financialPeriod === null ? null : normalizePeriod(server.current.financialPeriod);
      let yearId: number | null = server.current.financialYear?.id ?? period?.yearId ?? null;
      let missing = server.missing.map(toLevel);
      let options: ContextOptionsResponse | null = null;
      let notice: string | null = null;

      const stored = this.readStored(user.id);
      let fetched: ContextOptionsResponse | null = null;
      if (stored !== null) {
        fetched = server.companies.some((candidate) => candidate.id === stored.companyId) ? await this.optionsOrNull(stored.companyId) : null;
        if (generation !== this.generation) {
          return;
        }

        const chosenBranch = fetched === null || stored.branchId === null ? null : fetched.branches.find((candidate) => candidate.id === stored.branchId);
        if (fetched !== null && (stored.branchId === null || chosenBranch !== undefined)) {
          options = fetched;
          // The server resolved a period for its own company: it is this tab's only if the tab works in that company too.
          const theirs = server.current.company?.id === fetched.company.id ? period : null;
          const theirsYear = theirs === null ? null : yearId;
          const own = stored.periodId === null ? undefined : fetched.periods.find((candidate) => candidate.id === stored.periodId && isSelectable(candidate));
          company = fetched.company;
          branch = chosenBranch ?? null;
          period = own ?? theirs;
          yearId = own?.yearId ?? theirsYear;
          missing = branch === null && fetched.branches.length > 0 ? ['branch'] : [];
          if (stored.periodId !== null && own === undefined) {
            notice = PERIOD_GONE;
          }
        } else {
          notice = COMPANY_OR_BRANCH_GONE;
        }
      }

      if (options === null && company !== null) {
        // The company's lists may already have been fetched for the tab's own choice (when only its branch was no longer good).
        options = fetched?.company.id === company.id ? fetched : await this.fetchOptions(company.id);
        if (generation !== this.generation) {
          return;
        }
      }

      this.adopt(server.companies, options, company, branch, period, yearId, missing, user.id);
      if (notice !== null) {
        this.noticeState.set(notice);
      }
    } catch (error) {
      if (generation === this.generation) {
        this.state.update((state) => ({
          ...state,
          load: 'error',
          message: ApiError.from(error).message,
        }));
      }
    }
  }

  /** The header's "Try again". */
  retry(): void {
    void this.load();
  }

  /**
   * The person chose `id` at one level of the header.
   *
   *  - **Company**: moves to it; the server resolves its branch and period (the ones last used there, else its own rules).
   *  - **Branch**: stays in the company and in the period (a period's status is the company's, not the branch's).
   *  - **Year**: proposes one of its periods (`proposePeriod`), and works in that. A year with no period to work in has none to propose.
   *  - **Period**: works in it, in its year. A Closed or Locked one can be chosen, to read what was posted.
   */
  select(level: ContextLevel, id: number | null): Promise<ContextChangeResult> {
    const { companyId, branchId, periodId, yearId } = this.state().selection;
    if (id === null || (level !== 'company' && companyId === null)) {
      return Promise.resolve({ ok: true });
    }

    switch (level) {
      case 'company':
        return this.apply({ companyId: id, branchId: null });
      case 'branch':
        return this.apply({ companyId: companyId as number, branchId: id, financialPeriodId: periodId });
      case 'period':
        return this.apply({ companyId: companyId as number, branchId, financialPeriodId: id });
      case 'year': {
        if (id === yearId) {
          return Promise.resolve({ ok: true });
        }
        const proposal = proposePeriod(this.state().periods, todayOf(new Date()), id);
        return proposal === null
          ? Promise.resolve({ ok: false, error: new ApiError(422, 'context.year_without_period', 'There is no period of that year to work in yet. A year has one once it is opened.') })
          : this.apply({ companyId: companyId as number, branchId, financialPeriodId: proposal.id });
      }
    }
  }

  /**
   * Works in this company, branch and period from now on. The server validates it, remembers it for the next sign-in and answers with the
   * context it resolved: a branch or period left out is chosen by its rule (the one remembered, the default, the only one) or reported as missing.
   */
  async apply(choice: { readonly companyId: number; readonly branchId: number | null; readonly financialPeriodId?: number | null }): Promise<ContextChangeResult> {
    const user = this.auth.user();
    if (user === null) {
      return { ok: false, error: new ApiError(401, 'auth.unauthenticated', 'Your session has ended. Sign in again.') };
    }

    const generation = ++this.generation;
    this.pendingState.set(true);
    try {
      const response = await firstValueFrom(this.api.choose(choice));
      if (generation !== this.generation) {
        // The person chose something else while this was on its way: that choice is the one that counts, and this answer is not used.
        return { ok: true };
      }

      const company = response.current.company;
      const options = company === null ? null : await this.fetchOptions(company.id);
      if (generation === this.generation) {
        const { branch, financialPeriod, financialYear } = response.current;
        const period = financialPeriod === null ? null : normalizePeriod(financialPeriod);
        this.adopt(response.companies, options, company, branch, period, financialYear?.id ?? period?.yearId ?? null, response.missing.map(toLevel), user.id);
      }
      return { ok: true };
    } catch (error) {
      const failure = ApiError.from(error);
      if (generation === this.generation) {
        // The header may be showing what the person chose: say again what is true, so that it goes back to it.
        this.state.update((current) => ({ ...current }));
        // A refusal says the context this tab holds is stale: start from what the server resolves.
        if (failure.code.startsWith('context.')) {
          void this.load();
        }
      }
      return { ok: false, error: failure };
    } finally {
      if (generation === this.generation) {
        this.pendingState.set(false);
      }
    }
  }

  /** The branches, years and periods of a company, without choosing it: what the selection dialog shows once a company is picked. */
  async optionsFor(companyId: number): Promise<
    | {
        readonly ok: true;
        readonly branches: readonly ContextOption[];
        readonly years: readonly ContextOption[];
        readonly periods: readonly PeriodOption[];
        /** The period proposed for each year, by the year's id. */
        readonly proposals: Readonly<Record<number, number>>;
        /** The period to start from in this company, when it has one to work in: the one nearest to today. */
        readonly proposedPeriodId: number | null;
      }
    | { readonly ok: false; readonly error: ApiError }
  > {
    try {
      const options = await this.fetchOptions(companyId);
      return {
        ok: true,
        branches: options.branches.map(toOption),
        years: options.years.map((year) => toYearOption(year, options.periods)),
        periods: options.periods.map(toPeriodOption),
        proposals: proposalsOf(options.years, options.periods, todayOf(new Date())),
        proposedPeriodId: proposePeriod(options.periods, todayOf(new Date()))?.id ?? null,
      };
    } catch (error) {
      return { ok: false, error: ApiError.from(error) };
    }
  }

  /**
   * Checks that what this tab holds is still allowed (the company is on, the branch is still one of the person's): when the tab comes back to the
   * front, and when a response says the person's access changed. If it is not, the context is resolved again.
   */
  async validate(force = false): Promise<void> {
    const now = Date.now();
    const { companyId, branchId } = this.state().selection;
    if (this.state().load !== 'ready' || companyId === null || (!force && now - this.validatedAt < MIN_VALIDATE_INTERVAL_MS)) {
      return;
    }
    this.validatedAt = now;

    const generation = this.generation;
    try {
      const options = await this.fetchOptions(companyId);
      if (generation !== this.generation) {
        return;
      }
      if (branchId !== null && !options.branches.some((candidate) => candidate.id === branchId)) {
        await this.startOver();
        return;
      }
      if (this.periodWentAway(options)) {
        await this.startOver(PERIOD_GONE);
        return;
      }
      this.state.update((state) => ({ ...state, branches: options.branches, years: options.years, periods: options.periods }));

      // The person's access changed, so the companies they may choose may have too.
      const server = await firstValueFrom(this.api.current());
      if (generation === this.generation) {
        this.state.update((state) => (sameRefs(state.companies, server.companies) ? state : { ...state, companies: server.companies }));
      }
    } catch {
      if (generation === this.generation) {
        await this.startOver();
      }
    }
  }

  /** What this tab holds is no longer allowed: forget it, say so, and take what the server resolves. */
  private async startOver(notice = 'Your access changed, so your working context was reset.'): Promise<void> {
    this.storage.clear();
    this.noticeState.set(notice);
    await this.load();
  }

  /**
   * The period the person is working in was offered and is not any more: it was switched off, or so was its year. (A period that was never in the
   * list is not "gone"; that is a list that disagrees with the server, which a reload would only repeat.)
   */
  private periodWentAway(options: ContextOptionsResponse): boolean {
    const { periodId } = this.state().selection;
    return periodId !== null && this.state().periods.some((period) => period.id === periodId) && !options.periods.some((period) => period.id === periodId && isSelectable(period));
  }

  // ---- internals -------------------------------------------------------------------------------------------------------------------

  /** Reads the companies the person may choose, and the lists of the company they work in, again; the choice itself is left alone. */
  private async refreshLists(): Promise<void> {
    const { load, selection } = this.state();
    if (load !== 'ready' && load !== 'empty') {
      return;
    }

    const generation = this.generation;
    try {
      const server = await firstValueFrom(this.api.current());
      if (generation !== this.generation) {
        return;
      }
      if (load === 'empty' || selection.companyId === null) {
        // There was nothing to work in, and now there is: start from what the server resolves.
        if (server.companies.length > 0) {
          await this.load();
        }
        return;
      }

      const options = await this.fetchOptions(selection.companyId);
      if (generation !== this.generation) {
        return;
      }
      if (this.periodWentAway(options)) {
        await this.startOver(PERIOD_GONE);
        return;
      }
      this.state.update((state) =>
        sameRefs(state.companies, server.companies) && sameRefs(state.branches, options.branches) && sameRefs(state.years, options.years) && samePeriods(state.periods, options.periods)
          ? state
          : { ...state, companies: server.companies, branches: options.branches, years: options.years, periods: options.periods },
      );
    } catch {
      // A failed look at the lists is not a failed context: the next change of access, or the next try, looks again.
    }
  }

  private reset(forgetTab: boolean): void {
    this.generation++;
    this.validatedAt = 0;
    this.authzVersion = null;
    if (forgetTab) {
      this.storage.clear();
      this.wasSignedIn = false;
    }
    this.noticeState.set(null);
    this.pendingState.set(false);
    this.state.set(INITIAL);
  }

  /**
   * Takes what is resolved as the context, and the lists that go with it. `yearId` is the year of the period: the period alone says where the
   * person works, and the year is how it was found.
   */
  private adopt(
    companies: readonly ContextRef[],
    options: ContextOptionsResponse | null,
    company: ContextRef | null,
    branch: ContextRef | null,
    period: PeriodRef | null,
    yearId: number | null,
    missing: readonly ContextLevel[],
    userId: number,
  ): void {
    const branches = options?.branches ?? [];
    const periods = options?.periods ?? [];
    // The server's rule picks the only branch there is. It says "missing" when its answer came before the first branch of a company that was just added
    // had reached Identity; by the time the list is here the branch is, and there is nothing left to choose.
    const onlyBranch = branch === null && missing.includes('branch') && branches.length === 1 ? branches[0] : null;
    const chosenBranch = branch ?? onlyBranch;
    const chosenYear = period === null ? null : (yearId ?? periods.find((candidate) => candidate.id === period.id)?.yearId ?? period.yearId ?? null);
    const selection: ContextSelection = { companyId: company?.id ?? null, branchId: chosenBranch?.id ?? null, yearId: chosenYear, periodId: period?.id ?? null };

    // A period is asked for when there is none and there is one to choose: never a silent default. (A company with no year, or none that is open,
    // has nothing to ask for, as it has no branch to ask for when it has no branches.)
    const periodToChoose = company !== null && period === null && periods.some(isSelectable);
    this.state.set({
      load: companies.length === 0 ? 'empty' : 'ready',
      companies,
      branches,
      years: options?.years ?? [],
      periods,
      selection,
      missing: [
        ...missing.filter(
          (level) => level !== 'year' && level !== 'period' && !(level === 'branch' && (branches.length === 0 || onlyBranch !== null)),
        ),
        ...(periodToChoose ? (['period'] as const) : []),
      ],
    });
    this.validatedAt = Date.now();

    if (selection.companyId === null) {
      this.storage.clear();
    } else {
      this.storage.write(JSON.stringify({ userId, companyId: selection.companyId, branchId: selection.branchId, periodId: selection.periodId }));
    }
  }

  private readStored(userId: number): { readonly companyId: number; readonly branchId: number | null; readonly periodId: number | null } | null {
    const raw = this.storage.read();
    if (raw === null) {
      return null;
    }
    try {
      const value: unknown = JSON.parse(raw);
      if (typeof value === 'object' && value !== null) {
        const { userId: owner, companyId, branchId, periodId } = value as Record<string, unknown>;
        // Another person's choice (a shared computer) is never used. An entry from before there were periods has none.
        if (owner === userId && typeof companyId === 'number' && (branchId === null || typeof branchId === 'number') && (periodId === undefined || periodId === null || typeof periodId === 'number')) {
          return { companyId, branchId, periodId: periodId ?? null };
        }
      }
    } catch {
      // A damaged entry is the same as none.
    }
    this.storage.clear();
    return null;
  }

  /** The lists of a company, with every period's status in the application's own spelling. */
  private async fetchOptions(companyId: number): Promise<ContextOptionsResponse> {
    return normalizeOptions(await firstValueFrom(this.api.options(companyId)));
  }

  /** The lists of a company, or nothing if they cannot be had (the company is not the person's, or the server did not answer). */
  private async optionsOrNull(companyId: number): Promise<ContextOptionsResponse | null> {
    try {
      return await this.fetchOptions(companyId);
    } catch {
      return null;
    }
  }
}
