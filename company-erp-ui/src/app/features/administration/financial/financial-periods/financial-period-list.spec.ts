import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../../testing/dom';
import { monthsOf2026, pageOf, periodSummary, yearSummary } from '../../../../../testing/financial';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { FinancialYearsApi } from '../financial-years/financial-years-api';
import { FinancialPeriodList } from './financial-period-list';
import type { FinancialPeriodSummary } from './financial-period-models';
import { FinancialPeriodsApi } from './financial-periods-api';

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialPeriod;

describe('FinancialPeriodList', () => {
  const list = vi.fn<FinancialPeriodsApi['list']>();
  const run = vi.fn();
  const deactivate = vi.fn(() => of(undefined as never));
  const listYears = vi.fn();
  const opened: RecordModalRequest[] = [];
  const ask = vi.fn(() => Promise.resolve(true));
  const askReason = vi.fn(() => Promise.resolve<string | null>('The auditors found a mistake.'));
  const refreshNow = vi.fn(() => Promise.resolve());
  const refreshSoon = vi.fn();
  const requestSelection = vi.fn();
  const selection = signal({ companyId: 1 as number | null, branchId: 11, yearId: 41 as number | null, periodId: null });
  const key = signal('1/11/');
  /** The year the person works in, as the store holds it: a signal, so what reads it follows it. */
  const workingYear = signal<{ id: number; code: string; name: string } | null>(null);
  let allowed: (code: string) => boolean;

  const [JAN, FEB, MAR, APR] = monthsOf2026(1, 4);
  const LOCKED = { ...JAN, status: 'Locked' as const };
  const CLOSED = { ...FEB, status: 'Closed' as const };
  const OPEN = { ...MAR, status: 'Open' as const };
  const DRAFT = { ...APR, status: 'Draft' as const };
  const DELETED = periodSummary({ id: 55, sequenceNumber: 5, code: '2026-05', name: 'May 2026', startDate: '2026-05-01', endDate: '2026-05-31', isDeleted: true });
  const ALL: FinancialPeriodSummary[] = [LOCKED, CLOSED, OPEN, DRAFT, DELETED];

  const YEARS = [yearSummary(), yearSummary({ id: 40, code: 'FY2025', name: '2025', startDate: '2025-01-01', endDate: '2025-12-31', status: 'Closed' })];

  beforeEach(() => {
    opened.length = 0;
    list.mockReset().mockReturnValue(of(pageOf(ALL)));
    listYears.mockReset().mockReturnValue(of(pageOf(YEARS)));
    [run, deactivate, ask, askReason, refreshNow, refreshSoon, requestSelection].forEach((call) => call.mockClear());
    run.mockReturnValue(of(null));
    ask.mockResolvedValue(true);
    selection.set({ companyId: 1, branchId: 11, yearId: 41, periodId: null });
    key.set('1/11/');
    workingYear.set({ id: 41, code: 'FY2026', name: '2026' });
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'financial-periods', component: FinancialPeriodList }]),
        { provide: FinancialPeriodsApi, useValue: { list, run, deactivate, activate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: FinancialYearsApi, useValue: { list: listYears } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
        {
          provide: WorkingContextStore,
          useValue: { selection, key, company: () => ({ id: 1, code: 'NWT', name: 'Northwind Traders' }), year: workingYear, refreshNow, refreshSoon, requestSelection },
        },
        {
          provide: RecordModals,
          useValue: {
            open: (_definition: unknown, request: RecordModalRequest): RecordModalHandle<unknown> => {
              opened.push(request);
              return { result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined };
            },
          },
        },
      ],
    });
  });

  async function open(url = '/financial-periods') {
    const harness = await RouterTestingHarness.create(url);
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  const buttonsOf = (element: HTMLElement, name: string) =>
    [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(`, ${name}`));
  const buttonLabelled = (element: HTMLElement, label: string) => [...element.querySelectorAll('button')].find((button) => button.getAttribute('aria-label') === label) as HTMLButtonElement;
  const lastParams = () => list.mock.calls.at(-1)?.[0] as Record<string, string | number>;

  async function menuOf(harness: RouterTestingHarness, element: HTMLElement, name: string) {
    buttonLabelled(element, `More actions, ${name}`).click();
    harness.detectChanges();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="menuitem"]').length).toBeGreaterThan(0));
    return [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].map((item) => ({
      label: textOf(item.querySelector('.item-label') as HTMLElement),
      reason: item.querySelector('.item-description') === null ? '' : textOf(item.querySelector('.item-description') as HTMLElement),
      disabled: item.getAttribute('aria-disabled') === 'true',
      press: () => item.click(),
    }));
  }

  /** The options of the select labelled `label`, once it is opened. */
  async function optionsOf(harness: RouterTestingHarness, element: HTMLElement, label: string) {
    const select = [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith(label)) as HTMLButtonElement;
    select.click();
    harness.detectChanges();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));
    return [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  }

  it('says what it is, and shows the periods with their dates and where they stand in a drawing and a word', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Financial periods');
    const text = textOf(element);
    expect(text).toContain('Northwind Traders');
    expect(text).toContain('2026-03');
    expect(text).toContain('March 2026');
    expect(text).toContain('1 Mar 2026');
    expect(text).toContain('31 Mar 2026');
    expect(text).toContain('FY2026');
    const badges = [...element.querySelectorAll('tbody tr')].map((row) => row.querySelector('erp-status-badge'));
    expect(badges.map((badge) => textOf(badge as HTMLElement))).toEqual(['Locked', 'Closed', 'Open', 'Draft', 'Draft']);
    expect(badges.map((badge) => badge?.getAttribute('data-tone'))).toEqual(['danger', 'warning', 'success', 'neutral', 'neutral']);
    expect(badges.every((badge) => badge?.querySelector('erp-icon svg') !== null)).toBe(true);
    expect(text).toContain('Deleted');
  });

  describe('the year', () => {
    it('is the year the person works in, until they choose another', async () => {
      await open();

      expect(lastParams()).toEqual({ page: 1, pageSize: 25, sortBy: 'sequenceNumber', sortDirection: 'asc', status: 'all', financialYearId: 41 });
    });

    it('is every year when there is none that the person works in', async () => {
      workingYear.set(null);
      selection.set({ companyId: 1, branchId: 11, yearId: null, periodId: null });
      await open();

      expect(lastParams()).not.toHaveProperty('financialYearId');
    });

    it('is the year the address says, when it is one of the company\'s', async () => {
      await open('/financial-periods?year=40');

      await vi.waitFor(() => expect(lastParams()['financialYearId']).toBe(40));
    });

    it('is every year when the address says so', async () => {
      await open('/financial-periods?year=all');

      expect(lastParams()).not.toHaveProperty('financialYearId');
      expect(lastParams()).not.toHaveProperty('year');
    });

    it('is the year the person works in, still, when the address names a year that is not the company\'s (a link from another company)', async () => {
      const { harness } = await open('/financial-periods?year=999');
      harness.detectChanges();

      await vi.waitFor(() => expect(lastParams()['financialYearId']).toBe(41));
    });

    it('can be chosen from a list of the years, with "All years" first, each with its code and where it stands', async () => {
      const { harness, element } = await open();

      const options = await optionsOf(harness, element, 'Financial year');

      expect(options.map((option) => textOf(option))).toEqual(['All years', '2026FY2026 · Draft', '2025FY2025 · Closed']);
    });

    it('shows the year that is listed as the one chosen', async () => {
      const { element } = await open();

      await vi.waitFor(() => {
        const select = [...element.querySelectorAll('erp-select')].find((candidate) => textOf(candidate as HTMLElement).startsWith('Financial year')) as HTMLElement;
        expect(textOf(select)).toContain('2026');
      });
    });

    it('goes into the address when the person chooses another, and the list asks for that year', async () => {
      const { harness, element } = await open();
      const options = await optionsOf(harness, element, 'Financial year');

      options.find((option) => textOf(option).startsWith('2025'))?.click();

      await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('year=40'));
      await vi.waitFor(() => expect(lastParams()['financialYearId']).toBe(40));
    });

    it('goes into the address as "all" when the person chooses every year', async () => {
      const { harness, element } = await open();
      const options = await optionsOf(harness, element, 'Financial year');

      options.find((option) => textOf(option).startsWith('All years'))?.click();

      await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('year=all'));
      await vi.waitFor(() => expect(lastParams()).not.toHaveProperty('financialYearId'));
    });

    it('follows the working context when the person changes the year at the top of the page, if they have not chosen one here', async () => {
      const { harness } = await open();
      list.mockClear();

      workingYear.set({ id: 40, code: 'FY2025', name: '2025' });
      key.set('1/11/50');
      harness.detectChanges();

      await vi.waitFor(() => expect(lastParams()?.['financialYearId']).toBe(40));
    });

    it('is the year the person works in even for a person who may see periods and not years', async () => {
      listYears.mockReturnValue(throwError(() => new ApiError(403, 'auth.permission_denied', 'No.')));
      const { harness, element } = await open();

      const options = await optionsOf(harness, element, 'Financial year');

      expect(options.map((option) => textOf(option))).toEqual(['All years', '2026FY2026']);
      expect(lastParams()['financialYearId']).toBe(41);
    });
  });

  it('asks the API for the address\'s page, sort, search and filters', async () => {
    await open('/financial-periods?page=2&pageSize=10&sort=code:desc&q=dec&status=inactive&lifecycle=Closed&year=all');

    expect(list).toHaveBeenCalledWith({ page: 2, pageSize: 10, sortBy: 'code', sortDirection: 'desc', search: 'dec', status: 'inactive', lifecycle: 'Closed' });
  });

  describe('opening a record', () => {
    it('opens a new period\'s modal from Add, and a record\'s from its code, with the record in the address', async () => {
      const { harness, element } = await open();

      buttonByName(element, 'Add financial period').click();
      expect(opened).toEqual([{ mode: 'create' }]);

      const link = [...element.querySelectorAll('a')].find((candidate) => candidate.textContent?.trim() === '2026-03') as HTMLAnchorElement;
      expect(link.getAttribute('href')).toBe('/financial-periods?view=53');
      link.click();
      await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/financial-periods?view=53'));
      harness.detectChanges();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 53 }));
    });

    it('does not offer Add to a person who may not add', async () => {
      allowed = (code) => code !== PERMISSIONS.create;
      const { element } = await open();

      expect(() => buttonByName(element, 'Add financial period')).toThrow();
    });

    it('opens the edit modal from a row\'s Edit button', async () => {
      const { harness, element } = await open();

      buttonByName(element, 'Edit, March 2026').click();
      await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('edit=53'));
      harness.detectChanges();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 53 }));
    });
  });

  describe('what a row offers', () => {
    it('is View and Edit, then what the status allows, for a person who may do it all', async () => {
      const { harness, element } = await open();

      expect(buttonsOf(element, 'April 2026')).toEqual(['View, April 2026', 'Edit, April 2026', 'More actions, April 2026']);
      expect((await menuOf(harness, element, 'April 2026')).map((item) => item.label)).toEqual(['Open', 'Deactivate', 'Delete']);
    });

    it('offers an Open period to be closed, and says why it cannot be switched off or deleted', async () => {
      const { harness, element } = await open();

      const menu = await menuOf(harness, element, 'March 2026');

      expect(menu.map((item) => [item.label, item.disabled])).toEqual([
        ['Close', false],
        ['Deactivate', true],
        ['Delete', true],
      ]);
      expect(menu[1].reason).toBe('An open period cannot be switched off. Close it first.');
      expect(menu[2].reason).toBe('Only a period that was never opened can be deleted.');
    });

    it('offers a Closed period to be locked or reopened, and says why it cannot be edited', async () => {
      const { harness, element } = await open();

      expect(buttonLabelled(element, 'Edit, February 2026').disabled).toBe(true);
      expect((await menuOf(harness, element, 'February 2026')).map((item) => item.label)).toEqual(['Lock', 'Reopen', 'Deactivate', 'Delete']);
    });

    it('offers a Locked period only to be reopened', async () => {
      const { harness, element } = await open();

      expect((await menuOf(harness, element, 'January 2026')).map((item) => item.label)).toEqual(['Reopen', 'Deactivate', 'Delete']);
    });

    it('offers a deleted period only to be looked at and brought back', async () => {
      const { element } = await open();

      expect(buttonsOf(element, 'May 2026')).toEqual(['View, May 2026', 'Restore, May 2026']);
    });

    it('does not offer, to a person who may not reopen a locked period, to reopen it', async () => {
      allowed = (code) => code !== PERMISSIONS.reopenLocked;
      const { harness, element } = await open();

      expect((await menuOf(harness, element, 'January 2026')).map((item) => item.label)).toEqual(['Deactivate', 'Delete']);
    });
  });

  describe('moving a period along', () => {
    it('asks first, does it, says so, and brings the list and the header up to date', async () => {
      const { harness, element } = await open();
      list.mockClear();

      (await menuOf(harness, element, 'April 2026')).find((item) => item.label === 'Open')?.press();

      await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Open April 2026?', message: 'Posting will be allowed in April 2026.' }));
      expect(run).toHaveBeenCalledWith('open', 54, undefined);
      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('April 2026 opened.'));
      expect(list).toHaveBeenCalled();
      expect(refreshNow).toHaveBeenCalled();
      expect(refreshSoon).toHaveBeenCalled();
    });

    it('closes an open one the same way', async () => {
      const { harness, element } = await open();

      (await menuOf(harness, element, 'March 2026')).find((item) => item.label === 'Close')?.press();

      await vi.waitFor(() => expect(run).toHaveBeenCalledWith('close', 53, undefined));
    });

    it('reopens with the reason the person gives', async () => {
      const { harness, element } = await open();

      (await menuOf(harness, element, 'January 2026')).find((item) => item.label === 'Reopen')?.press();

      await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen January 2026?', label: 'Reason' }));
      expect(run).toHaveBeenCalledWith('reopen', 51, 'The auditors found a mistake.');
    });

    it('does nothing when the person says no', async () => {
      ask.mockResolvedValue(false);
      const { harness, element } = await open();

      (await menuOf(harness, element, 'April 2026')).find((item) => item.label === 'Open')?.press();
      await vi.waitFor(() => expect(ask).toHaveBeenCalled());

      expect(run).not.toHaveBeenCalled();
    });

    it('says what the server said when it refuses, and changes nothing', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_not_open', 'The year of April 2026 is not open.')));
      const { harness, element } = await open();

      (await menuOf(harness, element, 'April 2026')).find((item) => item.label === 'Open')?.press();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('The year of April 2026 is not open.'));
      expect(refreshNow).not.toHaveBeenCalled();
    });

    it('tells the header that a period that is switched off is gone from what it offers', async () => {
      const { harness, element } = await open();

      (await menuOf(harness, element, 'April 2026')).find((item) => item.label === 'Deactivate')?.press();

      await vi.waitFor(() => expect(deactivate).toHaveBeenCalledWith(54));
      await vi.waitFor(() => expect(refreshNow).toHaveBeenCalled());
    });
  });

  describe('with no company', () => {
    it('has nothing to list, says so, and offers to choose one', async () => {
      selection.set({ companyId: null, branchId: null as never, yearId: null, periodId: null });
      const harness = await RouterTestingHarness.create('/financial-periods');
      harness.detectChanges();
      const element = harness.routeNativeElement as HTMLElement;

      expect(textOf(element)).toContain('Choose a company first');
      expect(list).not.toHaveBeenCalled();
      buttonByName(element, 'Choose a company').click();
      expect(requestSelection).toHaveBeenCalledOnce();
    });
  });

  it('sorts when a header is pressed, from the first page', async () => {
    const { element } = await open('/financial-periods?page=3');

    buttonByName(element, 'Code').click();

    await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('sort=code'));
    expect(TestBed.inject(Router).url).not.toContain('page=');
  });

  it('says when nothing matches the filters, and when there are no periods at all', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open('/financial-periods?lifecycle=Locked');
    expect(textOf(element)).toContain('No financial period matches');
  });

  it('says there are no periods yet, and what to do', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    expect(textOf(element)).toContain('No financial periods yet');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
