import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../../testing/dom';
import { chooseOption, monthsOf2026, pageOf, periodDetail, yearDetail, yearSummary } from '../../../../../testing/financial';
import { ActivityLogApi } from '../../activity-log/activity-log-api';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { FinancialYearsApi } from '../financial-years/financial-years-api';
import { FinancialPeriodForm } from './financial-period-form';
import type { FinancialPeriodDetail } from './financial-period-models';
import { FinancialPeriodsApi } from './financial-periods-api';

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialPeriod;

const YEARS = [yearSummary(), yearSummary({ id: 40, code: 'FY2025', name: '2025', startDate: '2025-01-01', endDate: '2025-12-31', status: 'Closed' })];

describe('FinancialPeriodForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const run = vi.fn();
  const listYears = vi.fn();
  const getYear = vi.fn();
  const ask = vi.fn();
  const askReason = vi.fn();
  const refreshNow = vi.fn(() => Promise.resolve());
  const refreshSoon = vi.fn();
  const recordHistory = vi.fn();
  let allowed: (code: string) => boolean;
  let address: Record<string, string>;
  /** The route the form was opened from: what the address says, which a test changes before it opens a form. */
  const route = { snapshot: { queryParamMap: convertToParamMap({}) } };
  let workingYear: { id: number; code: string; name: string } | null;

  beforeEach(() => {
    [create, update, run, listYears, getYear, ask, askReason, refreshNow, refreshSoon, recordHistory].forEach((call) => call.mockReset());
    recordHistory.mockReturnValue(of([]));
    listYears.mockReturnValue(of(pageOf(YEARS)));
    getYear.mockReturnValue(of(yearDetail({ periods: monthsOf2026(1, 3, 'Open') })));
    run.mockReturnValue(of(null));
    ask.mockResolvedValue(true);
    askReason.mockResolvedValue('The auditors found a mistake.');
    refreshNow.mockResolvedValue(undefined);
    allowed = () => true;
    address = {};
    workingYear = { id: 41, code: 'FY2026', name: '2026' };
    TestBed.configureTestingModule({
      providers: [
        { provide: FinancialPeriodsApi, useValue: { create, update, run } },
        { provide: FinancialYearsApi, useValue: { list: listYears, get: getYear } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
        { provide: ActivityLogApi, useValue: { recordHistory, get: vi.fn() } },
        { provide: WorkingContextStore, useValue: { selection: () => ({ companyId: 1, branchId: 11, yearId: workingYear?.id ?? null, periodId: null }), year: () => workingYear, refreshNow, refreshSoon } },
        { provide: ActivatedRoute, useValue: route },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const footer = () => [...dialog().querySelectorAll<HTMLButtonElement>('.footer button')].map((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim());
  const messages = () => [...dialog().querySelectorAll('.error')].map((error) => error.textContent?.trim());
  /** Lets the page catch up with what has just happened (a zoneless view is not brought up to date by itself in a test). */
  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open(mode: 'create' | 'edit' | 'view', record: FinancialPeriodDetail | null = null) {
    route.snapshot = { queryParamMap: convertToParamMap(address) };
    const ref = TestBed.inject(ModalService).open<FinancialPeriodForm, FinancialPeriodDetail, RecordModalData<FinancialPeriodDetail>>(FinancialPeriodForm, {
      title: 'Financial period',
      mode,
      saveAndNew: mode === 'create',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** The fields of a period filled in by a person, one after the other and each with the page brought up to date, for the year 2026. */
  async function fillIn(sequence = '4', code = '2026-04', name = 'April 2026', start = '2026-04-01', end = '2026-04-30') {
    for (const [label, text] of [['Sequence', sequence], ['Code', code], ['Name', name], ['Start date', start], ['End date', end]] as const) {
      typeInto(field(label), text);
      await settle();
    }
  }

  describe('adding a period', () => {
    it('starts in the year the person works in, once the years are known, and asks for the rest', async () => {
      await open('create');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('2026'));
      expect(field('Code').value).toBe('');
      expect(field('Name').value).toBe('');
      expect(textOf(dialog())).toContain('Active');

      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
      expect(textOf(dialog())).toContain('Name is required.');
      // The start was suggested, and the end was not.
      expect(textOf(dialog())).toContain('End date is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('starts in the year the list was showing, when it said one', async () => {
      address = { year: '40' };
      await open('create');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('2025'));
      expect(getYear).toHaveBeenCalledWith(40);
    });

    it('suggests what comes next in the year: the next number, and the day after the last period ends', async () => {
      await open('create');

      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      expect(field('Start date').value).toBe('2026-04-01');
      expect(getYear).toHaveBeenCalledWith(41);
    });

    it('suggests the first day of the year, and number 1, for a year that has no period yet', async () => {
      getYear.mockReturnValue(of(yearDetail({ periods: [] })));
      await open('create');

      await vi.waitFor(() => expect(field('Sequence').value).toBe('1'));
      expect(field('Start date').value).toBe('2026-01-01');
    });

    it('suggests no start for a year whose last day is already covered: the day after would be outside it', async () => {
      getYear.mockReturnValue(of(yearDetail({ periods: monthsOf2026(1, 12, 'Open') })));
      await open('create');

      await vi.waitFor(() => expect(field('Sequence').value).toBe('13'));
      expect(field('Start date').value).toBe('');
    });

    it('works out where the next period begins from the periods that are not deleted, and numbers it after every one of them', async () => {
      const [january, february, march] = monthsOf2026(1, 3, 'Open');
      getYear.mockReturnValue(of(yearDetail({ periods: [january, february, { ...march, isDeleted: true }] })));
      await open('create');

      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      expect(field('Start date').value).toBe('2026-03-01');
    });

    it('does not write over what the person has typed, and is not a change that the person has to discard', async () => {
      getYear.mockReturnValue(of(yearDetail({ periods: monthsOf2026(1, 3, 'Open') })));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      expect(ref.dirty()).toBe(false);

      typeInto(field('Sequence'), '9');
      await chooseOption(dialog(), 'Financial year', '2025');
      await vi.waitFor(() => expect(getYear).toHaveBeenCalledWith(40));

      expect(field('Sequence').value).toBe('9');
    });

    it('limits the dates to the year\'s, and the end to the start', async () => {
      await open('create');
      await vi.waitFor(() => expect(field('Start date').value).toBe('2026-04-01'));

      expect(field('Start date').getAttribute('min')).toBe('2026-01-01');
      expect(field('Start date').getAttribute('max')).toBe('2026-12-31');
      expect(field('End date').getAttribute('min')).toBe('2026-04-01');
      expect(field('End date').getAttribute('max')).toBe('2026-12-31');

      typeInto(field('Start date'), '2026-04-15');
      await vi.waitFor(() => expect(field('End date').getAttribute('min')).toBe('2026-04-15'));
    });

    it('says when a date is outside the year, or an end comes before its start', async () => {
      await open('create');
      await vi.waitFor(() => expect(field('Start date').value).toBe('2026-04-01'));

      typeInto(field('Start date'), '2025-12-15');
      typeInto(field('End date'), '2026-04-30');
      field('Start date').dispatchEvent(new Event('blur'));
      await vi.waitFor(() => expect(messages()).toContain('Choose a date from 1 Jan 2026 to 31 Dec 2026.'));

      typeInto(field('Start date'), '2026-04-15');
      typeInto(field('End date'), '2026-04-10');
      field('End date').dispatchEvent(new Event('blur'));
      await vi.waitFor(() => expect(messages()).toContain('Choose a date from 15 Apr 2026 to 31 Dec 2026.'));
    });

    it('refuses a sequence that is not a whole number', async () => {
      await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));

      typeInto(field('Sequence'), 'four');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Sequence is not in the expected format.'));
      expect(create).not.toHaveBeenCalled();
    });

    it('sends what was typed, with the year, and closes with the period that was saved', async () => {
      create.mockReturnValue(of(periodDetail({ id: 99, code: '2026-04' })));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      await fillIn('4', ' 2026-04 ', ' April 2026 ');

      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.id).toBe(99);
      expect(create).toHaveBeenCalledExactlyOnceWith({
        financialYearId: 41,
        sequenceNumber: 4,
        code: '2026-04',
        name: 'April 2026',
        startDate: '2026-04-01',
        endDate: '2026-04-30',
        isActive: true,
      });
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Financial period added.']);
    });

    it('puts the server\'s refusal of overlapping dates beside the dates, and stays open', async () => {
      create.mockReturnValue(
        throwError(() => new ApiError(422, 'financial.period_overlap', 'These dates overlap March 2026.', { startDate: ['These dates overlap March 2026.'] })),
      );
      await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      await fillIn();

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(messages()).toContain('These dates overlap March 2026.'));
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
      expect(field('Name').value).toBe('April 2026');
    });

    it('puts a refusal that names no field but belongs to the dates beside the start date', async () => {
      create.mockReturnValue(throwError(() => new ApiError(422, 'financial.not_in_year', 'The period must lie within 2026.')));
      await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      await fillIn();

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(messages()).toContain('The period must lie within 2026.'));
    });

    it('puts a refusal that belongs to no field in the alert above the form, with the year it was refused for', async () => {
      create.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_locked', 'A locked year takes no new period.')));
      await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      await fillIn();

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(dialog().querySelector('erp-alert[tone="danger"]')?.textContent).toContain('A locked year takes no new period.'));
      expect(field('Code').value).toBe('2026-04');
    });

    it('has no footer actions of the life cycle: there is no period to move along yet', async () => {
      await open('create');

      expect(footer()).toEqual(['Cancel', 'Save and New', 'Save']);
    });

    it('keeps the year when it is saved and started again, and suggests what comes next', async () => {
      create.mockReturnValue(of(periodDetail({ id: 99 })));
      await open('create');
      await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));
      await fillIn();
      getYear.mockReturnValue(of(yearDetail({ periods: monthsOf2026(1, 4, 'Open') })));

      buttonByName(dialog(), 'Save and New').click();

      await vi.waitFor(() => expect(field('Sequence').value).toBe('5'));
      expect(field('Start date').value).toBe('2026-05-01');
      expect(textOf(dialog())).toContain('2026');
      // The form starts over: what was typed is gone, and the year stays.
      await settle();
      expect(field('Code').value).toBe('');
      expect(field('Name').value).toBe('');
    });
  });

  describe('changing a period', () => {
    it('shows it, with its year in a field that cannot be changed, and sends the version it was loaded with', async () => {
      update.mockReturnValue(of(periodDetail({ name: 'Dec 2026', version: 8 })));
      const ref = await open('edit', periodDetail());

      expect(field('Name').value).toBe('December 2026');
      expect(field('Sequence').value).toBe('12');
      expect(field('Start date').value).toBe('2026-12-01');
      expect(dialog().querySelector('button[role="combobox"][aria-readonly="true"]')).not.toBeNull();
      expect(footer()).toContain('Open period');

      typeInto(field('Name'), 'Dec 2026');
      // Something typed: the actions that act on the saved period wait.
      await vi.waitFor(() => expect([...dialog().querySelectorAll<HTMLButtonElement>('.footer button')].find((button) => button.textContent?.includes('Open period'))?.disabled).toBe(true));
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.name).toBe('Dec 2026');
      expect(update).toHaveBeenCalledExactlyOnceWith(
        52,
        expect.objectContaining({ sequenceNumber: 12, code: '2026-12', name: 'Dec 2026', startDate: '2026-12-01', endDate: '2026-12-31', isActive: true, version: 7 }),
      );
      expect(update.mock.calls[0][1]).not.toHaveProperty('financialYearId');
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Financial period saved.']);
    });

    it('tells the person why the actions wait while there is something typed that is not saved', async () => {
      await open('edit', periodDetail());
      expect(textOf(dialog())).not.toContain('Save your changes before');

      typeInto(field('Name'), 'Dec 2026');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Save your changes before opening, closing, locking or reopening this period'));
    });

    it('lets an open period be renamed and nothing else, and says so', async () => {
      update.mockReturnValue(of(periodDetail({ status: 'Open', name: 'Dec 2026' })));
      await open('edit', periodDetail({ status: 'Open' }));

      expect(textOf(dialog())).toContain('An open period can only be renamed.');
      expect(field('Name').value).toBe('December 2026');
      expect(() => field('Code')).toThrow();
      expect(() => field('Start date')).toThrow();
      expect(textOf(dialog())).toContain('2026-12');
      expect(textOf(dialog())).toContain('1 December 2026');

      typeInto(field('Name'), 'Dec 2026');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(update).toHaveBeenCalledOnce());
      expect(update).toHaveBeenCalledWith(52, expect.objectContaining({ code: '2026-12', name: 'Dec 2026', startDate: '2026-12-01', endDate: '2026-12-31', sequenceNumber: 12, version: 7 }));
    });

    it.each([
      ['Closed', 'A closed period cannot be changed. Reopen it to make changes.'],
      ['Locked', 'A locked period cannot be changed. Reopen it to make changes.'],
    ] as const)('lets a %s period be changed in nothing, and says so, and sends nothing', async (status, sentence) => {
      const ref = await open('edit', periodDetail({ status }));

      expect(textOf(dialog())).toContain(sentence);
      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);

      buttonByName(dialog(), 'Save').click();

      const closed = await lastValueFrom(ref.closed);
      expect(closed?.id).toBe(52);
      expect(update).not.toHaveBeenCalled();
      expect(TestBed.inject(NotificationService).toasts()).toEqual([]);
    });

    it('opens the period again as it is now, and says so, when someone else changed it in the meantime', async () => {
      update.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.')));
      const ref = await open('edit', periodDetail());

      typeInto(field('Name'), 'Changed');
      buttonByName(dialog(), 'Save').click();

      // The form closes its own modal with the request, and whoever opened it opens the same record for editing again (RecordModals).
      const result = await lastValueFrom(ref.closed);
      expect(typeof result).toBe('symbol');
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual([
        expect.stringContaining('Someone else changed this period while you were editing it'),
      ]);
    });

    it('puts a refusal to rename a closed period in the alert, and keeps what was typed', async () => {
      update.mockReturnValue(throwError(() => new ApiError(422, 'financial.edit_not_allowed', 'A period that is open can only be renamed.')));
      await open('edit', periodDetail({ status: 'Open' }));

      typeInto(field('Name'), 'Changed');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(dialog().querySelector('erp-alert[tone="danger"]')?.textContent).toContain('A period that is open can only be renamed.'));
      expect(field('Name').value).toBe('Changed');
    });
  });

  describe('looking at a period', () => {
    it('shows it as plain text with where it stands, and Close, and Edit for a person who may', async () => {
      await open('view', periodDetail({ status: 'Open', statusChangedAt: '2026-12-02T10:30:00Z', statusChangedByName: 'Ada Lovelace' }));

      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);
      expect(textOf(dialog())).toContain('December 2026');
      expect(textOf(dialog())).toContain('1 December 2026');
      expect(textOf(dialog())).toContain('31 December 2026');
      expect(textOf(dialog())).toContain('Open');
      expect(textOf(dialog())).toContain('Ada Lovelace');
      expect(footer()).toEqual(['Close period', 'Edit', 'Close']);
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('says the status with a drawing and a word, never colour alone', async () => {
      await open('view', periodDetail({ status: 'Locked' }));

      const badge = dialog().querySelector('.body erp-status-badge') as HTMLElement;
      expect(badge.textContent?.trim()).toBe('Locked');
      expect(badge.getAttribute('data-tone')).toBe('danger');
      expect(badge.querySelector('erp-icon svg')).not.toBeNull();
    });

    it.each(['Closed', 'Locked'] as const)('does not offer Edit for a period that is %s: nothing in it can be changed', async (status) => {
      await open('view', periodDetail({ status }));

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('does not offer Edit for a period that is deleted, nor any action', async () => {
      await open('view', periodDetail({ isDeleted: true }));

      expect(footer()).toEqual(['Close']);
    });

    it('does not offer Edit to a person who may not', async () => {
      allowed = (code) => code !== PERMISSIONS.edit;
      await open('view', periodDetail({ status: 'Open' }));

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('asks to be opened for editing when Edit is pressed', async () => {
      const ref = await open('view', periodDetail());

      buttonByName(dialog(), 'Edit').click();

      expect(typeof (await lastValueFrom(ref.closed))).toBe('symbol');
    });
  });

  describe('the history of the period', () => {
    const historyButton = () => [...dialog().querySelectorAll<HTMLButtonElement>('button')].find((button) => button.textContent?.trim() === 'History of this period');

    it('is one button away, in Where it stands: it opens what was done to the period, in a modal over this one, from the activity log', async () => {
      await open('view', periodDetail());

      historyButton()?.click();

      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]')).toHaveLength(2));
      expect(recordHistory).toHaveBeenCalledExactlyOnceWith('FinancialPeriod', '52');
      expect(textOf(document.querySelectorAll<HTMLElement>('[role="dialog"]')[1])).toContain('Financial period “December 2026” #52');
    });

    it('is there while changing a period, and not while adding one', async () => {
      await open('edit', periodDetail());
      expect(historyButton()).toBeDefined();
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('create');
      expect(historyButton()).toBeUndefined();
    });

    it('is not there for a person who may not read the activity log', async () => {
      allowed = (code) => code !== ADMINISTRATION_PERMISSIONS.activityLog.view;
      await open('view', periodDetail());

      expect(historyButton()).toBeUndefined();
    });

    it('is not there when the period is itself the second modal over the page, as it is when it is opened from the Periods tab of its year', async () => {
      await open('view', periodDetail({ id: 51, name: 'November 2026' }));
      await open('view', periodDetail());
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"] form')).toHaveLength(2));
      const forms = [...document.querySelectorAll<HTMLElement>('[role="dialog"]')];

      expect([...forms[0].querySelectorAll('button')].some((button) => button.textContent?.trim() === 'History of this period')).toBe(true);
      expect([...forms[1].querySelectorAll('button')].some((button) => button.textContent?.trim() === 'History of this period')).toBe(false);
    });
  });

  describe('the actions of the life cycle in the footer', () => {
    it.each([
      ['Draft', ['Open period']],
      ['Open', ['Close period']],
      ['Closed', ['Lock period', 'Reopen period']],
      ['Locked', ['Reopen period']],
    ] as const)('for a %s period are %j, for a person who holds every permission', async (status, expected) => {
      await open('view', periodDetail({ status }));

      expect(footer().filter((label) => label?.endsWith(' period'))).toEqual(expected);
    });

    it('are the ones the person may do: a locked period is reopened with the permission for a locked one, not the one for a closed one', async () => {
      allowed = (code) => code !== PERMISSIONS.reopenLocked;
      await open('view', periodDetail({ status: 'Locked' }));
      expect(footer()).toEqual(['Close']);
      TestBed.inject(ModalService).closeAll();

      allowed = (code) => code === PERMISSIONS.reopenLocked || code === PERMISSIONS.view;
      await open('view', periodDetail({ status: 'Locked' }));
      await vi.waitFor(() => expect(footer()).toEqual(['Reopen period', 'Close']));
    });

    it('are none for a person who holds none of them', async () => {
      allowed = (code) => !([PERMISSIONS.open, PERMISSIONS.close, PERMISSIONS.lock, PERMISSIONS.reopen, PERMISSIONS.reopenLocked] as string[]).includes(code);
      await open('view', periodDetail({ status: 'Closed' }));

      expect(footer()).toEqual(['Close']);
    });

    it('open the period when the person confirms, and close the modal with it, the list being told by the modal that opened it', async () => {
      run.mockReturnValue(of(periodDetail({ status: 'Open', version: 8 })));
      const ref = await open('view', periodDetail());

      buttonByName(dialog(), 'Open period').click();

      const result = await lastValueFrom(ref.closed);
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Open December 2026?', message: 'Posting will be allowed in December 2026.' }));
      expect(run).toHaveBeenCalledExactlyOnceWith('open', 52, undefined);
      expect(result).toMatchObject({ id: 52, status: 'Open', version: 8 });
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('December 2026 opened.');
    });

    it('do nothing when the person does not confirm', async () => {
      ask.mockResolvedValue(false);
      await open('view', periodDetail());

      buttonByName(dialog(), 'Open period').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalled());

      expect(run).not.toHaveBeenCalled();
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });

    it('reopen a closed period with the reason the person gives', async () => {
      const ref = await open('view', periodDetail({ status: 'Closed' }));

      buttonByName(dialog(), 'Reopen period').click();

      await lastValueFrom(ref.closed);
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen December 2026?', label: 'Reason' }));
      expect(run).toHaveBeenCalledExactlyOnceWith('reopen', 52, 'The auditors found a mistake.');
    });

    it('say what the server said when it refuses, and stay open', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_not_open', 'The year of December 2026 is not open.')));
      await open('view', periodDetail());

      buttonByName(dialog(), 'Open period').click();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('The year of December 2026 is not open.'));
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', periodDetail({ status: 'Open' }));

    await expectNoAxeViolations(dialog());
  });

  it('has nothing an accessibility check can fault when adding one', async () => {
    await open('create');
    await vi.waitFor(() => expect(field('Sequence').value).toBe('4'));

    await expectNoAxeViolations(dialog());
  });

  it('has nothing an accessibility check can fault when looking at one', async () => {
    await open('view', periodDetail({ status: 'Closed', statusChangedAt: '2026-12-02T10:30:00Z', statusChangedByName: 'Ada Lovelace' }));

    await expectNoAxeViolations(dialog());
  });
});
