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
import { pageOf, yearSummary } from '../../../../../testing/financial';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { FinancialYearList } from './financial-year-list';
import type { FinancialYearSummary } from './financial-year-models';
import { FinancialYearsApi } from './financial-years-api';

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialYear;

describe('FinancialYearList', () => {
  const list = vi.fn<FinancialYearsApi['list']>();
  const run = vi.fn();
  const deactivate = vi.fn(() => of(undefined as never));
  const remove = vi.fn(() => of(undefined as never));
  const opened: RecordModalRequest[] = [];
  const ask = vi.fn(() => Promise.resolve(true));
  const askReason = vi.fn(() => Promise.resolve<string | null>('The auditors found a mistake.'));
  const refreshNow = vi.fn(() => Promise.resolve());
  const refreshSoon = vi.fn();
  const requestSelection = vi.fn();
  const selection = signal({ companyId: 1 as number | null, branchId: 11, yearId: null, periodId: null });
  const key = signal('1/11/');
  let allowed: (code: string) => boolean;

  const DRAFT = yearSummary({ id: 41, code: 'FY2026', name: '2026', periodCount: 12 });
  const OPEN = yearSummary({ id: 40, code: 'FY2025', name: '2025', startDate: '2025-01-01', endDate: '2025-12-31', status: 'Open', periodCount: 12 });
  const CLOSED = yearSummary({ id: 39, code: 'FY2024', name: '2024', startDate: '2024-01-01', endDate: '2024-12-31', status: 'Closed', periodCount: 12 });
  const LOCKED = yearSummary({ id: 38, code: 'FY2023', name: '2023', startDate: '2023-01-01', endDate: '2023-12-31', status: 'Locked', periodCount: 12, isActive: false });
  const DELETED = yearSummary({ id: 37, code: 'FY2027', name: '2027', startDate: '2027-01-01', endDate: '2027-12-31', isDeleted: true });
  const ALL: FinancialYearSummary[] = [DRAFT, OPEN, CLOSED, LOCKED, DELETED];

  beforeEach(() => {
    opened.length = 0;
    list.mockReset().mockReturnValue(of(pageOf(ALL)));
    [run, deactivate, remove, ask, askReason, refreshNow, refreshSoon, requestSelection].forEach((call) => call.mockClear());
    run.mockReturnValue(of(null));
    ask.mockResolvedValue(true);
    selection.set({ companyId: 1, branchId: 11, yearId: null, periodId: null });
    key.set('1/11/');
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'financial-years', component: FinancialYearList }]),
        { provide: FinancialYearsApi, useValue: { list, run, deactivate, activate: vi.fn(), remove, restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
        { provide: WorkingContextStore, useValue: { selection, key, company: () => ({ id: 1, code: 'NWT', name: 'Northwind Traders' }), refreshNow, refreshSoon, requestSelection } },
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

  async function open(url = '/financial-years') {
    const harness = await RouterTestingHarness.create(url);
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  /** What the buttons of a row are called, in the order they are shown: the first two are buttons, the rest are in the menu. */
  const buttonsOf = (element: HTMLElement, name: string) =>
    [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(`, ${name}`));
  const buttonLabelled = (element: HTMLElement, label: string) => [...element.querySelectorAll('button')].find((button) => button.getAttribute('aria-label') === label) as HTMLButtonElement;

  /** Opens the menu of a row and says what is in it: each entry's name, and the reason it is off when there is one. */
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

  it('says what it is, and shows the years with their dates, where they stand in words and a drawing, and their periods', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Financial years');
    const text = textOf(element);
    expect(text).toContain('Northwind Traders');
    expect(text).toContain('FY2026');
    expect(text).toContain('1 Jan 2026');
    expect(text).toContain('31 Dec 2026');
    for (const word of ['Draft', 'Open', 'Closed', 'Locked']) {
      expect(text).toContain(word);
    }
    // The state of the record is not the state of its life: a year can be Locked and inactive.
    expect(text).toContain('Inactive');
    expect(text).toContain('Deleted');
    const badges = [...element.querySelectorAll('tbody tr')].map((row) => row.querySelector('erp-status-badge'));
    expect(badges.map((badge) => textOf(badge as HTMLElement))).toEqual(['Draft', 'Open', 'Closed', 'Locked', 'Draft']);
    expect(badges.map((badge) => badge?.getAttribute('data-tone'))).toEqual(['neutral', 'success', 'warning', 'danger', 'neutral']);
    expect(badges.every((badge) => badge?.querySelector('erp-icon svg') !== null)).toBe(true);
  });

  it('asks the API for the address\'s page, sort, search and filters, the life cycle as the API names it', async () => {
    await open('/financial-years?page=2&pageSize=10&sort=code:asc&q=fy&status=inactive&lifecycle=Open');

    expect(list).toHaveBeenCalledWith({ page: 2, pageSize: 10, sortBy: 'code', sortDirection: 'asc', search: 'fy', status: 'inactive', lifecycle: 'Open' });
  });

  it('starts with the year made last, every year that is not deleted, whatever its status', async () => {
    await open();

    expect(list).toHaveBeenCalledWith({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
  });

  it('takes a status that is not one for any status', async () => {
    await open('/financial-years?lifecycle=Archived');

    expect(list).toHaveBeenCalledWith(expect.not.objectContaining({ lifecycle: expect.anything() }));
  });

  it('filters by status when the person chooses one', async () => {
    const { harness, element } = await open();
    const select = [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Status')) as HTMLButtonElement;

    select.click();
    harness.detectChanges();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(5));
    expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option as HTMLElement))).toEqual(['Any', 'Draft', 'Open', 'Closed', 'Locked']);
    ([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].find((option) => textOf(option as HTMLElement) === 'Closed') as HTMLElement).click();

    await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('lifecycle=Closed'));
  });

  describe('opening a record', () => {
    it('opens a new year\'s modal from Add, and a record\'s from its code, with the record in the address', async () => {
      const { harness, element } = await open();

      buttonByName(element, 'Add financial year').click();
      expect(opened).toEqual([{ mode: 'create' }]);

      const link = [...element.querySelectorAll('a')].find((candidate) => candidate.textContent?.trim() === 'FY2026') as HTMLAnchorElement;
      expect(link.getAttribute('href')).toBe('/financial-years?view=41');
      link.click();
      await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/financial-years?view=41'));
      harness.detectChanges();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 41 }));
    });

    it('does not offer Add to a person who may not add', async () => {
      allowed = (code) => code !== PERMISSIONS.create;
      const { element } = await open();

      expect(() => buttonByName(element, 'Add financial year')).toThrow();
    });

    it('opens the edit modal from a row\'s Edit button', async () => {
      const { harness, element } = await open();

      buttonByName(element, 'Edit, 2026').click();
      await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('edit=41'));
      harness.detectChanges();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 41 }));
    });

    it('opens the record on its Periods tab from a row\'s menu', async () => {
      const { harness, element } = await open();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Periods')?.press();

      await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('view=41'));
      expect(TestBed.inject(Router).url).toContain('tab=periods');
    });
  });

  describe('what a row offers', () => {
    it('is View and Edit, then, in the menu, what the status allows (a Draft can be opened and deleted), for a person who may do it all', async () => {
      const { harness, element } = await open();

      expect(buttonsOf(element, '2026')).toEqual(['View, 2026', 'Edit, 2026', 'More actions, 2026']);
      expect((await menuOf(harness, element, '2026')).map((item) => item.label)).toEqual(['Periods', 'Open', 'Deactivate', 'Delete']);
    });

    it('offers an Open year to be closed, and says why it cannot be switched off or deleted instead of leaving those out', async () => {
      const { harness, element } = await open();

      const menu = await menuOf(harness, element, '2025');

      expect(menu.map((item) => [item.label, item.disabled])).toEqual([
        ['Periods', false],
        ['Close', false],
        ['Deactivate', true],
        ['Delete', true],
      ]);
      expect(menu[2].reason).toBe('An open year cannot be switched off. Close it first.');
      expect(menu[3].reason).toBe('Only a year that was never opened can be deleted.');
    });

    it('offers a Closed year to be locked or reopened, and says why it cannot be edited', async () => {
      const { harness, element } = await open();

      expect(buttonLabelled(element, 'Edit, 2024').disabled).toBe(true);
      const menu = await menuOf(harness, element, '2024');

      expect(menu.map((item) => item.label)).toEqual(['Periods', 'Lock', 'Reopen', 'Deactivate', 'Delete']);
      expect(menu[4].disabled).toBe(true);
    });

    it('offers a Locked year only to be reopened', async () => {
      const { harness, element } = await open();

      const menu = await menuOf(harness, element, '2023');

      expect(menu.map((item) => item.label)).toEqual(['Periods', 'Reopen', 'Activate', 'Delete']);
    });

    it('offers a deleted year only to be looked at and brought back', async () => {
      const { element } = await open();

      expect(buttonsOf(element, '2027')).toEqual(['View, 2027', 'Restore, 2027']);
    });

    it('offers only what the person holds the permission for', async () => {
      allowed = (code) => !([PERMISSIONS.open, PERMISSIONS.delete, PERMISSIONS.edit] as string[]).includes(code);
      const { element } = await open();

      // View and Periods are all there is: both are buttons, and there is no menu.
      expect(buttonsOf(element, '2026')).toEqual(['View, 2026', 'Periods, 2026']);
    });

    it('says who may reopen a locked year: the permission for a locked one is not the one for a closed one', async () => {
      allowed = (code) => code !== PERMISSIONS.reopenLocked;
      const { harness, element } = await open();

      expect((await menuOf(harness, element, '2023')).map((item) => item.label)).toEqual(['Periods', 'Activate', 'Delete']);
    });
  });

  describe('moving a year along', () => {
    it('asks first, does it, says so, and brings the list and the header up to date', async () => {
      const { harness, element } = await open();
      list.mockClear();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Open')?.press();

      await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Open 2026?', message: 'Posting will be allowed in its periods.' }));
      expect(run).toHaveBeenCalledWith('open', 41, undefined);
      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('2026 opened.'));
      expect(list).toHaveBeenCalled();
      expect(refreshNow).toHaveBeenCalled();
      expect(refreshSoon).toHaveBeenCalled();
    });

    it('reopens with the reason the person gives', async () => {
      const { harness, element } = await open();
      TestBed.inject(ConfirmService);

      (await menuOf(harness, element, '2024')).find((item) => item.label === 'Reopen')?.press();

      await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen 2024?', label: 'Reason' }));
      expect(run).toHaveBeenCalledWith('reopen', 39, 'The auditors found a mistake.');
    });

    it('does nothing when the person says no', async () => {
      ask.mockResolvedValue(false);
      const { harness, element } = await open();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Open')?.press();
      await vi.waitFor(() => expect(ask).toHaveBeenCalled());

      expect(run).not.toHaveBeenCalled();
      expect(refreshNow).not.toHaveBeenCalled();
    });

    it('says what the server said when it refuses, and changes nothing', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_has_gap', '2026 cannot be opened: no period covers 1 March to 31 March.')));
      const { harness, element } = await open();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Open')?.press();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('2026 cannot be opened: no period covers 1 March to 31 March.'));
      expect(refreshNow).not.toHaveBeenCalled();
    });

    it('loads the list again when the year was changed by someone else', async () => {
      run.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.')));
      const { harness, element } = await open();
      list.mockClear();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Open')?.press();

      await vi.waitFor(() => expect(list).toHaveBeenCalled());
      expect(refreshNow).not.toHaveBeenCalled();
    });

    it('tells the header that a year that is switched off, or deleted, is gone from what it offers', async () => {
      const { harness, element } = await open();

      (await menuOf(harness, element, '2026')).find((item) => item.label === 'Deactivate')?.press();

      await vi.waitFor(() => expect(deactivate).toHaveBeenCalledWith(41));
      await vi.waitFor(() => expect(refreshNow).toHaveBeenCalled());
      expect(refreshSoon).toHaveBeenCalled();
    });
  });

  describe('with no company', () => {
    it('has nothing to list, says so, and offers to choose one', async () => {
      selection.set({ companyId: null, branchId: null as never, yearId: null, periodId: null });
      const harness = await RouterTestingHarness.create('/financial-years');
      harness.detectChanges();
      const element = harness.routeNativeElement as HTMLElement;

      expect(textOf(element)).toContain('Choose a company first');
      expect(list).not.toHaveBeenCalled();
      buttonByName(element, 'Choose a company').click();
      expect(requestSelection).toHaveBeenCalledOnce();
    });
  });

  it('loads again for another company', async () => {
    const { harness } = await open();
    list.mockClear();

    key.set('2/21/');
    harness.detectChanges();

    await vi.waitFor(() => expect(list).toHaveBeenCalled());
  });

  it('sorts when a header is pressed, from the first page', async () => {
    const { element } = await open('/financial-years?page=3');

    buttonByName(element, 'Code').click();

    await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('sort=code'));
    expect(TestBed.inject(Router).url).not.toContain('page=');
  });

  it('says when nothing matches the filters, and when there are no years at all', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open('/financial-years?lifecycle=Locked');
    expect(textOf(element)).toContain('No financial year matches');
  });

  it('says there are no years yet, and what to do', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    expect(textOf(element)).toContain('No financial years yet');
    expect(textOf(element)).toContain('Add the first financial year of Northwind Traders');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
