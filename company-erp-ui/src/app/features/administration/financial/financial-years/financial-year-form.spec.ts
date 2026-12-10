import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../../testing/dom';
import { monthsOf2026, periodSummary, yearDetail } from '../../../../../testing/financial';
import { ActivityLogApi } from '../../activity-log/activity-log-api';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { financialPeriodModal } from '../financial-periods/financial-period-modal';
import { FinancialPeriodsApi } from '../financial-periods/financial-periods-api';
import { FinancialYearForm } from './financial-year-form';
import type { FinancialYearDetail } from './financial-year-models';
import { FinancialYearsApi } from './financial-years-api';

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialYear;
const PERIOD_PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialPeriod;

describe('FinancialYearForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const run = vi.fn();
  const get = vi.fn();
  const runPeriod = vi.fn();
  const ask = vi.fn();
  const askReason = vi.fn();
  const refreshNow = vi.fn(() => Promise.resolve());
  const refreshSoon = vi.fn();
  const openRecord = vi.fn();
  const recordHistory = vi.fn();
  let allowed: (code: string) => boolean;
  /** The route the form was opened from: what the address says, which a test changes before it opens a form. */
  const route = { snapshot: { queryParamMap: convertToParamMap({}) } };

  beforeEach(() => {
    [create, update, run, get, runPeriod, ask, askReason, refreshNow, refreshSoon, openRecord, recordHistory].forEach((call) => call.mockReset());
    recordHistory.mockReturnValue(of([]));
    run.mockReturnValue(of(null));
    runPeriod.mockReturnValue(of(null));
    get.mockReturnValue(of(yearDetail()));
    ask.mockResolvedValue(true);
    askReason.mockResolvedValue('The auditors found a mistake.');
    refreshNow.mockResolvedValue(undefined);
    openRecord.mockReturnValue({ result: Promise.resolve(undefined), requestClose: () => Promise.resolve(true), close: () => undefined });
    allowed = () => true;
    route.snapshot = { queryParamMap: convertToParamMap({}) };
    TestBed.configureTestingModule({
      providers: [
        { provide: FinancialYearsApi, useValue: { create, update, run, get } },
        { provide: FinancialPeriodsApi, useValue: { run: runPeriod } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
        { provide: WorkingContextStore, useValue: { refreshNow, refreshSoon } },
        { provide: RecordModals, useValue: { open: openRecord } },
        { provide: ActivityLogApi, useValue: { recordHistory, get: vi.fn() } },
        { provide: ActivatedRoute, useValue: route },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const footer = () => [...dialog().querySelectorAll<HTMLButtonElement>('.footer button')].map((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim());
  const lifecycleLabels = () => footer().filter((label) => label?.endsWith(' year'));
  const messages = () => [...dialog().querySelectorAll('.error')].map((error) => error.textContent?.trim());
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const tabButton = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.textContent?.includes(name)) as HTMLButtonElement;

  /** Lets the page catch up with what has just happened (a zoneless view is not brought up to date by itself in a test). */
  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function type(label: string, text: string) {
    typeInto(field(label), text);
    await settle();
  }

  async function open(mode: 'create' | 'edit' | 'view', record: FinancialYearDetail | null = null, address: Record<string, string> = {}) {
    route.snapshot = { queryParamMap: convertToParamMap(address) };
    const ref = TestBed.inject(ModalService).open<FinancialYearForm, FinancialYearDetail, RecordModalData<FinancialYearDetail>>(FinancialYearForm, {
      title: 'Financial year',
      mode,
      saveAndNew: mode === 'create',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    await settle();
    return ref;
  }

  describe('adding a year', () => {
    it('asks for its code, name and dates, starts monthly and active, and has no tabs', async () => {
      await open('create');

      expect(field('Code').value).toBe('');
      expect(field('Name').value).toBe('');
      expect(textOf(dialog())).toContain('Monthly');
      expect(textOf(dialog())).toContain('Active');
      expect(dialog().querySelector('[role="tablist"]')).toBeNull();
      expect(footer()).toEqual(['Cancel', 'Save and New', 'Save']);

      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
      expect(textOf(dialog())).toContain('Name is required.');
      expect(textOf(dialog())).toContain('Start date is required.');
      expect(textOf(dialog())).toContain('End date is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('is a small modal: a form of a few fields, without the tabs of a year that exists', async () => {
      await open('create');

      expect((document.querySelector('.cdk-overlay-container .panel') as HTMLElement).dataset['size']).toBe('md');
    });

    it('suggests the end of the year from its start, a year on less a day, until the person writes one', async () => {
      await open('create');

      await type('Start date', '2026-01-01');
      expect(field('End date').value).toBe('2026-12-31');

      await type('Start date', '2026-07-01');
      expect(field('End date').value).toBe('2027-06-30');

      await type('End date', '2027-12-31');
      await type('Start date', '2026-01-01');
      expect(field('End date').value).toBe('2027-12-31');
    });

    it('suggests a leap year\'s end properly', async () => {
      await open('create');

      await type('Start date', '2027-03-01');

      expect(field('End date').value).toBe('2028-02-29');
    });

    it('does not let a year end on the day it begins: the earliest end is the day after', async () => {
      await open('create');
      await type('Start date', '2026-01-01');
      expect(field('End date').getAttribute('min')).toBe('2026-01-02');

      await type('End date', '2026-01-01');
      field('End date').dispatchEvent(new Event('blur'));
      await settle();

      expect(messages()).toContain('Choose a date on or after 2 Jan 2026.');
    });

    it('sends what was typed, monthly unless the person says otherwise, and closes with the year that was saved', async () => {
      create.mockReturnValue(of(yearDetail({ id: 9, code: 'FY2027' })));
      const ref = await open('create');

      await type('Code', ' FY2027 ');
      await type('Name', ' 2027 ');
      await type('Start date', '2027-01-01');
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.id).toBe(9);
      expect(create).toHaveBeenCalledExactlyOnceWith({ code: 'FY2027', name: '2027', startDate: '2027-01-01', endDate: '2027-12-31', isActive: true, periodPattern: 'monthly' });
      expect(toasts()).toEqual(['Financial year added.']);
    });

    it.each([
      ['Quarterly', 'quarterly'],
      ['None', 'none'],
    ] as const)('sends the periods as %s when the person chooses it', async (label, pattern) => {
      create.mockReturnValue(of(yearDetail({ id: 9 })));
      await open('create');
      await type('Code', 'FY2027');
      await type('Name', '2027');
      await type('Start date', '2027-01-01');

      [...dialog().querySelectorAll<HTMLButtonElement>('[role="radio"]')].find((radio) => radio.textContent?.trim() === label)?.click();
      await settle();
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(create).toHaveBeenCalledOnce());
      expect(create).toHaveBeenCalledWith(expect.objectContaining({ periodPattern: pattern }));
    });

    it('can be added inactive', async () => {
      create.mockReturnValue(of(yearDetail({ id: 9 })));
      await open('create');
      await type('Code', 'FY2027');
      await type('Name', '2027');
      await type('Start date', '2027-01-01');

      (dialog().querySelector('input[type="checkbox"]') as HTMLInputElement).click();
      await settle();
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(create).toHaveBeenCalledOnce());
      expect(create).toHaveBeenCalledWith(expect.objectContaining({ isActive: false }));
    });

    it('refuses a code with characters the server would refuse', async () => {
      await open('create');

      await type('Code', 'FY 2027');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is not in the expected format.'));
      expect(create).not.toHaveBeenCalled();
    });

    it('puts the server\'s refusal of dates that overlap another year beside the dates, and stays open with what was typed', async () => {
      create.mockReturnValue(
        throwError(() => new ApiError(422, 'financial.year_overlap', 'These dates overlap FY2026.', { startDate: ['These dates overlap FY2026.'], endDate: ['These dates overlap FY2026.'] })),
      );
      await open('create');
      await type('Code', 'FY2027');
      await type('Name', '2027');
      await type('Start date', '2026-07-01');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(messages().filter((message) => message === 'These dates overlap FY2026.')).toHaveLength(2));
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
      expect(field('Code').value).toBe('FY2027');
    });

    it('puts a refusal of a code that is taken beside the code, though the server gave the words with no field', async () => {
      create.mockReturnValue(throwError(() => new ApiError(409, 'financial.code_taken', 'Another year already has this code.')));
      await open('create');
      await type('Code', 'FY2026');
      await type('Name', '2026');
      await type('Start date', '2026-01-01');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(messages()).toContain('Another year already has this code.'));
    });
  });

  describe('changing a year', () => {
    const DRAFT = yearDetail({ periods: monthsOf2026(1, 3) });

    it('shows it in two tabs, Details and Periods, with the periods counted, and sends the version it was loaded with', async () => {
      update.mockReturnValue(of(yearDetail({ name: '2026-27', version: 4 })));
      const ref = await open('edit', DRAFT);

      expect([...dialog().querySelectorAll('[role="tab"]')].map((tab) => textOf(tab as HTMLElement))).toEqual(['Details', 'Periods 3']);
      expect(field('Code').value).toBe('FY2026');
      expect(field('Start date').value).toBe('2026-01-01');
      expect(dialog().querySelector('input[type="radio"], [role="radio"]')).toBeNull();

      await type('Name', '2026-27');
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.name).toBe('2026-27');
      expect(update).toHaveBeenCalledExactlyOnceWith(41, { code: 'FY2026', name: '2026-27', startDate: '2026-01-01', endDate: '2026-12-31', isActive: true, version: 3 });
      expect(update.mock.calls[0][1]).not.toHaveProperty('periodPattern');
      expect(toasts()).toEqual(['Financial year saved.']);
    });

    it('is a wide modal, because it has tabs', async () => {
      await open('edit', DRAFT);

      expect((document.querySelector('.cdk-overlay-container .panel') as HTMLElement).dataset['size']).toBe('xl');
    });

    it('does not suggest an end for a year that has one: that is for a year being added', async () => {
      await open('edit', DRAFT);

      await type('Start date', '2026-02-01');

      expect(field('End date').value).toBe('2026-12-31');
    });

    it('lets an open year be renamed and nothing else, and says so', async () => {
      update.mockReturnValue(of(yearDetail({ status: 'Open', name: '2026-27' })));
      await open('edit', yearDetail({ status: 'Open', periods: monthsOf2026(1, 3, 'Open') }));

      expect(textOf(dialog())).toContain('An open year can only be renamed.');
      expect(() => field('Code')).toThrow();
      expect(() => field('Start date')).toThrow();
      expect(textOf(dialog())).toContain('FY2026');
      expect(textOf(dialog())).toContain('31 December 2026');

      await type('Name', '2026-27');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(update).toHaveBeenCalledOnce());
      expect(update).toHaveBeenCalledWith(41, { code: 'FY2026', name: '2026-27', startDate: '2026-01-01', endDate: '2026-12-31', isActive: true, version: 3 });
    });

    it.each([
      ['Closed', 'A closed year cannot be changed. Reopen it to make changes.'],
      ['Locked', 'A locked year cannot be changed. Reopen it to make changes.'],
    ] as const)('lets a %s year be changed in nothing, says so, and sends nothing', async (status, sentence) => {
      const ref = await open('edit', yearDetail({ status }));

      expect(textOf(dialog())).toContain(sentence);
      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);

      buttonByName(dialog(), 'Save').click();

      expect((await lastValueFrom(ref.closed))?.id).toBe(41);
      expect(update).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
    });

    it('opens the year again as it is now, and says so, when someone else changed it in the meantime', async () => {
      update.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.')));
      const ref = await open('edit', DRAFT);

      await type('Name', 'Changed');
      buttonByName(dialog(), 'Save').click();

      expect(typeof (await lastValueFrom(ref.closed))).toBe('symbol');
      expect(toasts()).toEqual([expect.stringContaining('Someone else changed this year while you were editing it')]);
    });

    it('puts what the server refuses for the status the year is in in the alert, and keeps what was typed', async () => {
      update.mockReturnValue(throwError(() => new ApiError(422, 'financial.edit_not_allowed', 'An open year can only be renamed.')));
      await open('edit', DRAFT);

      await type('Name', 'Changed');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(dialog().querySelector('erp-alert[tone="danger"]')?.textContent).toContain('An open year can only be renamed.'));
      expect(field('Name').value).toBe('Changed');
    });

    it('opens on the Periods tab when the address asks for it', async () => {
      await open('view', DRAFT, { tab: 'periods' });

      expect(tabButton('Periods').getAttribute('aria-selected')).toBe('true');
      expect(dialog().querySelector('[role="tabpanel"][data-selected] table')).not.toBeNull();
    });
  });

  describe('looking at a year', () => {
    it('shows it as plain text with where it stands, and Close, and Edit for a person who may', async () => {
      await open('view', yearDetail({ status: 'Open', periods: monthsOf2026(1, 12, 'Open'), statusChangedAt: '2026-01-02T10:30:00Z', statusChangedByName: 'Ada Lovelace' }));

      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);
      expect(textOf(dialog())).toContain('1 January 2026');
      expect(textOf(dialog())).toContain('31 December 2026');
      expect(textOf(dialog())).toContain('Ada Lovelace');
      expect(footer()).toEqual(['Close year', 'Edit', 'Close']);
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('says the status with a drawing and a word, never colour alone', async () => {
      await open('view', yearDetail({ status: 'Locked' }));

      const badge = dialog().querySelector('.body [role="tabpanel"] erp-status-badge') as HTMLElement;
      expect(badge.textContent?.trim()).toBe('Locked');
      expect(badge.getAttribute('data-tone')).toBe('danger');
      expect(badge.querySelector('erp-icon svg')).not.toBeNull();
    });

    it.each(['Closed', 'Locked'] as const)('does not offer Edit for a year that is %s: nothing in it can be changed', async (status) => {
      await open('view', yearDetail({ status }));

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('does not offer Edit for a year that has been deleted, nor any action', async () => {
      await open('view', yearDetail({ isDeleted: true }));

      expect(footer()).toEqual(['Close']);
    });

    it('does not offer Edit to a person who may not', async () => {
      allowed = (code) => code !== PERMISSIONS.edit;
      await open('view', yearDetail({ status: 'Open' }));

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('asks to be opened for editing when Edit is pressed', async () => {
      const ref = await open('view', yearDetail());

      buttonByName(dialog(), 'Edit').click();

      expect(typeof (await lastValueFrom(ref.closed))).toBe('symbol');
    });
  });

  describe('the history of the year', () => {
    const YEAR = yearDetail({ periods: monthsOf2026(1, 3) });
    const historyButton = () => [...dialog().querySelectorAll<HTMLButtonElement>('button')].find((button) => button.textContent?.trim() === 'History of this year');

    it('is one button away, in Where it stands: it opens what was done to the year, in a modal over this one, from the activity log', async () => {
      await open('edit', YEAR);

      expect(textOf(dialog())).toContain('Where it stands');
      historyButton()?.click();

      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]')).toHaveLength(2));
      expect(recordHistory).toHaveBeenCalledExactlyOnceWith('FinancialYear', '41');
      expect(textOf(document.querySelectorAll<HTMLElement>('[role="dialog"]')[1])).toContain('History of this record');
      expect(textOf(document.querySelectorAll<HTMLElement>('[role="dialog"]')[1])).toContain('Financial year “2026” #41');
    });

    it('is there when looking at a year as well', async () => {
      await open('view', YEAR);

      expect(historyButton()).toBeDefined();
    });

    it('is not there while adding a year: there is nothing to have a history yet', async () => {
      await open('create');

      expect(historyButton()).toBeUndefined();
    });

    it('is not there for a person who may not read the activity log', async () => {
      allowed = (code) => code !== ADMINISTRATION_PERMISSIONS.activityLog.view;
      await open('edit', YEAR);

      expect(historyButton()).toBeUndefined();
    });

    it('is not there when the year is itself the second modal over the page, which cannot have another over it', async () => {
      await open('view', yearDetail({ id: 40, code: 'FY2025', name: '2025' }));
      await open('view', YEAR);
      const forms = [...document.querySelectorAll<HTMLElement>('[role="dialog"]')];

      expect([...forms[0].querySelectorAll('button')].some((button) => button.textContent?.trim() === 'History of this year')).toBe(true);
      expect([...forms[1].querySelectorAll('button')].some((button) => button.textContent?.trim() === 'History of this year')).toBe(false);
    });

    it('does not change what the footer offers, nor make the year dirty', async () => {
      await open('edit', YEAR);

      historyButton()?.click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]')).toHaveLength(2));

      expect(lifecycleLabels()).toEqual(['Open year']);
    });
  });

  describe('the actions of the life cycle in the footer', () => {
    it.each([
      ['Draft', ['Open year']],
      ['Open', ['Close year']],
      ['Closed', ['Lock year', 'Reopen year']],
      ['Locked', ['Reopen year']],
    ] as const)('for a %s year are %j, for a person who holds every permission', async (status, expected) => {
      await open('view', yearDetail({ status }));

      expect(lifecycleLabels()).toEqual(expected);
    });

    it('are the ones the person may do: a locked year is reopened with the permission for a locked one, not the one for a closed one', async () => {
      allowed = (code) => code !== PERMISSIONS.reopenLocked;
      await open('view', yearDetail({ status: 'Locked' }));
      expect(lifecycleLabels()).toEqual([]);
      TestBed.inject(ModalService).closeAll();

      allowed = (code) => code === PERMISSIONS.reopenLocked || code === PERMISSIONS.view || code === PERIOD_PERMISSIONS.view;
      await open('view', yearDetail({ status: 'Locked' }));
      expect(lifecycleLabels()).toEqual(['Reopen year']);
    });

    it('are none for a person who holds none of them', async () => {
      allowed = (code) => !([PERMISSIONS.open, PERMISSIONS.close, PERMISSIONS.lock, PERMISSIONS.reopen, PERMISSIONS.reopenLocked] as string[]).includes(code);
      await open('view', yearDetail({ status: 'Closed' }));

      expect(lifecycleLabels()).toEqual([]);
    });

    it('open the year when the person confirms, as the plan words it, and close the modal with it', async () => {
      run.mockReturnValue(of(yearDetail({ status: 'Open', version: 4 })));
      const ref = await open('view', yearDetail());

      buttonByName(dialog(), 'Open year').click();

      const result = await lastValueFrom(ref.closed);
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Open 2026?', message: 'Posting will be allowed in its periods.' }));
      expect(run).toHaveBeenCalledExactlyOnceWith('open', 41, undefined);
      expect(result).toMatchObject({ id: 41, status: 'Open', version: 4 });
      expect(toasts()).toContain('2026 opened.');
    });

    it('do nothing when the person does not confirm', async () => {
      ask.mockResolvedValue(false);
      await open('view', yearDetail());

      buttonByName(dialog(), 'Open year').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalled());

      expect(run).not.toHaveBeenCalled();
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });

    it('reopen a closed year with the reason the person gives', async () => {
      const ref = await open('view', yearDetail({ status: 'Closed' }));

      buttonByName(dialog(), 'Reopen year').click();

      await lastValueFrom(ref.closed);
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen 2026?', label: 'Reason' }));
      expect(run).toHaveBeenCalledExactlyOnceWith('reopen', 41, 'The auditors found a mistake.');
    });

    it('say what the server said when it refuses (a year that cannot close while a period is open), and stay open', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.periods_not_closed', 'March 2026 is not closed yet.')));
      await open('view', yearDetail({ status: 'Open' }));

      buttonByName(dialog(), 'Close year').click();

      await vi.waitFor(() => expect(toasts()).toContain('March 2026 is not closed yet.'));
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });

    it('wait while there is something typed that is not saved, and say why', async () => {
      await open('edit', yearDetail());
      const button = () => [...dialog().querySelectorAll<HTMLButtonElement>('.footer button')].find((candidate) => candidate.textContent?.includes('Open year')) as HTMLButtonElement;
      expect(button().disabled).toBe(false);

      await type('Name', 'Changed');

      expect(button().disabled).toBe(true);
      expect(textOf(dialog())).toContain('Save your changes before opening, closing, locking or reopening this year');
    });
  });

  describe('the Periods tab', () => {
    const PERIODS = [
      ...monthsOf2026(1, 1, 'Locked'),
      ...monthsOf2026(2, 2, 'Closed'),
      ...monthsOf2026(3, 3, 'Open'),
      ...monthsOf2026(4, 4, 'Draft'),
      { ...monthsOf2026(5, 5)[0], isDeleted: true },
    ];
    const YEAR = yearDetail({ status: 'Open', periods: PERIODS, periodCount: PERIODS.length });

    const rows = () => [...dialog().querySelectorAll<HTMLElement>('[role="tabpanel"][data-selected] tbody tr')];
    const rowOf = (name: string) => rows().find((row) => textOf(row).includes(name)) as HTMLElement;
    const actionNames = (name: string) => [...rowOf(name).querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '');

    async function openPeriods(year = YEAR) {
      const ref = await open('view', year);
      tabButton('Periods').click();
      await settle();
      return ref;
    }

    it('lists the periods of the year, with where each stands in a drawing and a word', async () => {
      await openPeriods();

      expect(rows().map((row) => textOf(row))).toEqual([
        expect.stringContaining('January 2026'),
        expect.stringContaining('February 2026'),
        expect.stringContaining('March 2026'),
        expect.stringContaining('April 2026'),
        expect.stringContaining('May 2026'),
      ]);
      expect(rows().map((row) => textOf(row.querySelector('erp-status-badge') as HTMLElement))).toEqual(['Locked', 'Closed', 'Open', 'Draft', 'Draft']);
      expect(rows().every((row) => row.querySelector('erp-status-badge erp-icon svg') !== null)).toBe(true);
    });

    it('says the dates as people write them', async () => {
      await openPeriods();

      expect(textOf(rowOf('March 2026'))).toContain('1 Mar 2026');
      expect(textOf(rowOf('March 2026'))).toContain('31 Mar 2026');
    });

    it('offers each row to be looked at, and the actions its status allows to a person who may', async () => {
      await openPeriods();

      expect(actionNames('April 2026')).toEqual(['View, April 2026', 'Open, April 2026']);
      expect(actionNames('March 2026')).toEqual(['View, March 2026', 'Close, March 2026']);
      // A closed period has two actions besides looking at it: the second is in the row's menu.
      expect(actionNames('February 2026')).toEqual(['View, February 2026', 'Lock, February 2026', 'More actions, February 2026']);
      expect(actionNames('January 2026')).toEqual(['View, January 2026', 'Reopen, January 2026']);
    });

    it('offers a deleted period only to be looked at', async () => {
      await openPeriods();

      expect(actionNames('May 2026')).toEqual(['View, May 2026']);
    });

    it('offers only what the person holds the permission for', async () => {
      allowed = (code) => code !== PERIOD_PERMISSIONS.open && code !== PERIOD_PERMISSIONS.close;
      await openPeriods();

      expect(actionNames('April 2026')).toEqual(['View, April 2026']);
      expect(actionNames('March 2026')).toEqual(['View, March 2026']);
    });

    it('is not there for a person who may not see periods', async () => {
      allowed = (code) => code !== PERIOD_PERMISSIONS.view;
      await open('view', YEAR);

      expect(tabButton('Periods')).toBeUndefined();
      expect(tabButton('Details')).toBeDefined();
    });

    it('opens a period as a record of its own, over this one, and reads the year again when it closes', async () => {
      await openPeriods();
      get.mockClear();
      get.mockReturnValue(of(yearDetail({ status: 'Open', periods: [...monthsOf2026(1, 2, 'Closed'), ...monthsOf2026(3, 3, 'Closed')] })));

      (rowOf('March 2026').querySelector('button[aria-label^="View"]') as HTMLButtonElement).click();
      await vi.waitFor(() => expect(openRecord).toHaveBeenCalledOnce());

      expect(openRecord).toHaveBeenCalledWith(financialPeriodModal, { mode: 'view', id: 53 }, { injector: expect.anything() });
      await vi.waitFor(() => expect(get).toHaveBeenCalledWith(41));
      await settle();
      expect(rows().map((row) => textOf(row.querySelector('erp-status-badge') as HTMLElement))).toEqual(['Closed', 'Closed', 'Closed']);
    });

    it('moves a period along from here: asks first, does it, says so, and brings the table and the header up to date', async () => {
      await openPeriods();
      get.mockReturnValue(of(yearDetail({ status: 'Open', periods: [...monthsOf2026(1, 2, 'Closed'), ...monthsOf2026(3, 3, 'Closed')] })));

      (rowOf('March 2026').querySelector('button[aria-label^="Close"]') as HTMLButtonElement).click();

      await vi.waitFor(() => expect(runPeriod).toHaveBeenCalledOnce());
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Close March 2026?', message: 'Nothing can be posted in it until it is reopened.' }));
      expect(runPeriod).toHaveBeenCalledWith('close', 53, undefined);
      await vi.waitFor(() => expect(toasts()).toContain('March 2026 closed.'));
      await vi.waitFor(() => expect(get).toHaveBeenCalledWith(41));
      expect(refreshNow).toHaveBeenCalled();
      expect(refreshSoon).toHaveBeenCalled();
      await settle();
      expect(rows().map((row) => textOf(row.querySelector('erp-status-badge') as HTMLElement))).toEqual(['Closed', 'Closed', 'Closed']);
      // The year itself is still open on screen: it is the period that was moved along.
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });

    it('says what the server said when it refuses, and changes nothing', async () => {
      runPeriod.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_not_open', 'The year of April 2026 is not open.')));
      await openPeriods();

      (rowOf('April 2026').querySelector('button[aria-label^="Open"]') as HTMLButtonElement).click();

      await vi.waitFor(() => expect(toasts()).toContain('The year of April 2026 is not open.'));
      expect(refreshNow).not.toHaveBeenCalled();
    });

    it('reopens a locked period with the reason the person gives', async () => {
      await openPeriods();
      get.mockReturnValue(of(YEAR));

      (rowOf('January 2026').querySelector('button[aria-label^="Reopen"]') as HTMLButtonElement).click();

      await vi.waitFor(() => expect(runPeriod).toHaveBeenCalledOnce());
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen January 2026?', label: 'Reason' }));
      expect(runPeriod).toHaveBeenCalledWith('reopen', 51, 'The auditors found a mistake.');
      await vi.waitFor(() => expect(toasts()).toContain('January 2026 reopened.'));
    });

    it('says there are no periods yet, and where to add them', async () => {
      await openPeriods(yearDetail({ periods: [] }));

      expect(textOf(dialog())).toContain('No periods yet');
      expect(textOf(dialog())).toContain('Add them in Financial periods');
    });
  });

  it('has nothing an accessibility check can fault when adding one', async () => {
    await open('create');

    await expectNoAxeViolations(dialog());
  });

  it('has nothing an accessibility check can fault when changing one', async () => {
    await open('edit', yearDetail({ status: 'Open', periods: monthsOf2026(1, 3, 'Open') }));

    await expectNoAxeViolations(dialog());
  });

  it('has nothing an accessibility check can fault when looking at its periods', async () => {
    await open('view', yearDetail({ status: 'Open', periods: [...monthsOf2026(1, 1, 'Locked'), ...monthsOf2026(2, 2, 'Closed'), ...monthsOf2026(3, 3, 'Open'), periodSummary({ id: 99, status: 'Draft' })] }));
    tabButton('Periods').click();
    await settle();

    await expectNoAxeViolations(dialog());
  });
});
