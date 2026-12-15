import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityItem, activityPage, at, lateSource } from '../../../../testing/activity';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { UsersApi } from '../users/users-api';
import { ActivityLogApi } from './activity-log-api';
import { ActivityLogList } from './activity-log-list';
import type { ActivityMeta } from './activity-models';

const META: ActivityMeta = {
  activityTypes: ['Create', 'Update', 'Delete', 'ChangeActiveBranch'],
  modules: ['Administration', 'Settings'],
  sections: ['Basic', 'Appearance'],
  entities: ['Company', 'FinancialYear', 'User'],
  sourceServices: ['administration', 'identity'],
};

const FIRST = activityItem({ id: 1003, activityDateTime: at(2026, 12, 10, 9, 15, 0), activityType: 'Create', actionDescription: "Created User 'grace'", username: 'ada', entity: 'User', recordId: '9', companyId: null, companyName: null, branchId: null, branchName: null, financialPeriodId: null, module: 'Administration', section: 'Basic', sourceService: 'identity' });
const SECOND = activityItem({ id: 1002, activityDateTime: at(2026, 12, 9, 13, 30, 12) });
const THIRD = activityItem({ id: 1001, activityDateTime: at(2026, 12, 8, 8, 0, 5), activityType: 'Delete', actionDescription: "Deleted Branch 'Old'", entity: 'Branch', recordId: '3', username: null });

describe('ActivityLogList', () => {
  const list = vi.fn();
  const meta = vi.fn();
  const sources = vi.fn();
  const recordHistory = vi.fn();
  const users = { list: vi.fn(), get: vi.fn() };
  const optionsFor = vi.fn();
  const opened: RecordModalRequest[] = [];
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    opened.length = 0;
    list.mockReset().mockReturnValue(of(activityPage([FIRST, SECOND, THIRD], { older: 'older-cursor' })));
    meta.mockReset().mockReturnValue(of(META));
    sources.mockReset().mockReturnValue(of([]));
    recordHistory.mockReset().mockReturnValue(of([SECOND]));
    users.list.mockReset().mockReturnValue(of({ items: [{ id: 7, username: 'grace', displayName: 'Grace Hopper' }], page: 1, pageSize: 10, totalCount: 1, totalPages: 1, hasPrevious: false, hasNext: false }));
    users.get.mockReset().mockReturnValue(of({ id: 7, username: 'grace', displayName: 'Grace Hopper' }));
    optionsFor.mockReset().mockResolvedValue({ ok: true, branches: [{ id: 21, label: 'Contoso Cambridge', description: 'CMB' }], periods: [{ id: 401, label: 'May 2026', description: 'Open · 2026-05' }] });
    allowed = () => true;

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'activity-log', component: ActivityLogList }]),
        { provide: ActivityLogApi, useValue: { list, meta, sources, recordHistory, get: vi.fn() } },
        { provide: UsersApi, useValue: users },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        {
          provide: WorkingContextStore,
          useValue: {
            view: () => ({
              companies: [
                { id: 1, label: 'Northwind Traders', description: 'NWT' },
                { id: 2, label: 'Contoso', description: 'CON' },
              ],
              branches: [{ id: 11, label: 'Head office', description: 'HQ' }],
              periods: [{ id: 301, label: 'December 2026', description: 'Open · 2026-12' }],
            }),
            selection: () => ({ companyId: 1, branchId: 11, yearId: 41, periodId: 301 }),
            optionsFor,
          },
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

  afterEach(() => TestBed.inject(ModalService).closeAll());

  async function open(url = '/activity-log') {
    const harness = await RouterTestingHarness.create(url);
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    const router = TestBed.inject(Router);
    return { harness, element, router, address: () => decodeURIComponent(router.url) };
  }

  /** Chooses `option` in the select that shows `current`, as a person does: opens its list in the overlay and presses the option. */
  async function chooseOption(root: ParentNode, current: string, option: string): Promise<void> {
    const trigger = [...root.querySelectorAll<HTMLButtonElement>('erp-select button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith(current));
    if (trigger === undefined) {
      throw new Error(`No select that shows "${current}".`);
    }

    trigger.click();
    const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
    await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
    const found = options().find((candidate) => textOf(candidate).includes(option));
    if (found === undefined) {
      throw new Error(`No option "${option}" for "${current}". Options: ${options().map((candidate) => textOf(candidate)).join(' | ')}`);
    }
    found.click();
  }

  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')];
  const cells = (row: HTMLElement) => [...row.children].map((cell) => textOf(cell));

  describe('what it shows', () => {
    it('is the activity log, with an entry in each row: when, what happened and of what kind, who, and where', async () => {
      const { element } = await open();

      expect(headingText(element)).toBe('Activity log');
      expect(rows(element)).toHaveLength(3);
      const second = cells(rows(element)[1]);
      expect(second[0]).toBe('9 Dec 2026, 13:30:12');
      expect(second[1]).toContain("Updated Company 'Northwind Traders' (name, email)");
      expect(second[1]).toContain('Update');
      expect(second[2]).toBe('ada');
      expect(second[3]).toBe('Company #1');
      expect(second[4]).toContain('Northwind Traders');
      expect(second[4]).toContain('Head office');
      expect(second[5]).toBe('December 2026');
      expect(second[6]).toBe('Administration');
    });

    it('names each row by what happened, which is what a screen reader says for it', async () => {
      const { element } = await open();

      const headers = rows(element).map((row) => textOf(row.querySelector('th[scope="row"]') as Element));
      expect(headers[0]).toContain("Created User 'grace'");
      expect(headers[1]).toContain("Updated Company 'Northwind Traders' (name, email)");
    });

    it('has the person and the time under the words as well, for a table that is too narrow for the columns that have them', async () => {
      const { element } = await open();

      const meta = rows(element)[1].querySelector('.meta') as HTMLElement;
      expect(textOf(meta)).toBe('ada 9 Dec 2026, 13:30:12');
      expect(meta.querySelector('time')?.getAttribute('datetime')).toBe(at(2026, 12, 9, 13, 30, 12));
      expect(textOf(rows(element)[2].querySelector('.meta') as Element)).toContain('System');
    });

    it('says the platform did it for an entry no person did, and shows a dash for what an entry is not about', async () => {
      const { element } = await open();

      expect(cells(rows(element)[2])[2]).toBe('System');
      const first = rows(element)[0];
      expect(textOf(first.children[4])).toContain('None');
      expect(textOf(first.children[5])).toContain('None');
    });

    it('says each kind of activity with a word and a drawing, and gives the time in UTC to whoever points at it', async () => {
      const { element } = await open();

      const badges = [...element.querySelectorAll('tbody erp-status-badge')];
      expect(badges.map((badge) => textOf(badge))).toEqual(['Create', 'Update', 'Delete']);
      expect(badges.every((badge) => badge.querySelector('erp-icon svg') !== null)).toBe(true);
      expect(rows(element)[1].querySelector('time')?.getAttribute('datetime')).toBe(at(2026, 12, 9, 13, 30, 12));
    });

    it('names the period by what the entry says, else by what the working context knows of it, and by its number where nobody does', async () => {
      list.mockReturnValue(
        of(
          activityPage([
            activityItem({ id: 7, financialPeriodId: 405, financialPeriodName: 'May 2026' }),
            activityItem({ id: 6, financialPeriodId: 301, financialPeriodName: null }),
            activityItem({ id: 5, financialPeriodId: 999, financialPeriodName: null }),
            activityItem({ id: 4, financialPeriodId: null, financialPeriodName: null }),
          ]),
        ),
      );
      const { element } = await open();

      expect(rows(element).map((row) => cells(row)[5])).toEqual(['May 2026', 'December 2026', '#999', expect.stringContaining('None')]);
    });

    it('says in the footer how many entries there are and which times are on screen', async () => {
      const { element } = await open();

      expect(textOf(element.querySelector('erp-keyset-paginator .range') as Element)).toBe('3 entries, from 10 Dec 2026, 09:15:00 back to 8 Dec 2026, 08:00:05');
    });

    it('says it plainly for one entry, and when there are none', async () => {
      list.mockReturnValue(of(activityPage([SECOND])));
      const { element, harness } = await open();
      expect(textOf(element.querySelector('erp-keyset-paginator .range') as Element)).toBe('1 entry, 9 Dec 2026, 13:30:12');

      list.mockReturnValue(of(activityPage([])));
      await harness.navigateByUrl('/activity-log?q=zzz');
      await vi.waitFor(() => expect(textOf(element.querySelector('erp-keyset-paginator .range') as Element)).toBe('No entries'));
    });
  });

  describe('what it asks for', () => {
    it('asks for the newest page when the address says nothing', async () => {
      await open();

      expect(list).toHaveBeenCalledWith({ limit: 50 });
      expect(meta).toHaveBeenCalledTimes(1);
    });

    it('asks for what the address says: the cursor, the size, the search and every filter', async () => {
      await open('/activity-log?before=abc&pageSize=100&q=ada&userId=7&companyId=1&branchId=11&financialPeriodId=301&module=Administration&section=Basic&entity=Company&from=2026-12-01&to=2026-12-09&activityType=Create&activityType=Update');

      expect(list).toHaveBeenCalledWith({
        limit: 100,
        before: 'abc',
        search: 'ada',
        userId: '7',
        companyId: '1',
        branchId: '11',
        financialPeriodId: '301',
        module: 'Administration',
        section: 'Basic',
        entity: 'Company',
        from: '2026-12-01',
        to: '2026-12-09',
        activityType: ['Create', 'Update'],
      });
    });

    it('asks for no range at all when the first day is after the last: the picker says what is wrong, and nothing is asked that the server would refuse', async () => {
      await open('/activity-log?from=2026-12-31&to=2026-12-01');

      expect(list).toHaveBeenCalledWith({ limit: 50 });
    });

    it('is a list that is asked again for every change of the address, and keeps the rows it has meanwhile', async () => {
      const { element, harness } = await open();
      list.mockReturnValue(of(activityPage([THIRD])));

      await harness.navigateByUrl('/activity-log?module=Settings');
      await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith({ limit: 50, module: 'Settings' }));
      harness.detectChanges();

      expect(rows(element)).toHaveLength(1);
    });
  });

  describe('paging', () => {
    it('offers Older when the server gave a cursor, and goes there by the address', async () => {
      const { element, address } = await open();
      expect(buttonByName(element, 'Older').disabled).toBe(false);
      expect(buttonByName(element, 'Newer').disabled).toBe(true);

      buttonByName(element, 'Older').click();

      await vi.waitFor(() => expect(address()).toBe('/activity-log?before=older-cursor'));
    });

    it('offers Newer and Newest anywhere but the newest page, and goes by the cursor the server gave', async () => {
      list.mockReturnValue(of(activityPage([SECOND], { older: 'o', newer: 'newer-cursor' })));
      const { element, address } = await open('/activity-log?before=abc');
      expect(buttonByName(element, 'Newer').disabled).toBe(false);
      expect(buttonByName(element, 'Newest').disabled).toBe(false);

      buttonByName(element, 'Newer').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log?after=newer-cursor'));
    });

    it('goes to the newest page with Newest, and with Newer when the server had no cursor to give', async () => {
      list.mockReturnValue(of(activityPage([SECOND], { older: 'o' })));
      const { element, address, harness } = await open('/activity-log?before=abc');

      buttonByName(element, 'Newer').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log'));

      await harness.navigateByUrl('/activity-log?before=xyz');
      buttonByName(element, 'Newest').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
    });

    it('has nothing newer to offer on a page that was reached by going newer and that the server says is the newest', async () => {
      list.mockReturnValue(of(activityPage(Array.from({ length: 25 }, (_, index) => activityItem({ id: 2000 - index })), { older: 'o' })));
      const { element } = await open('/activity-log?pageSize=25&after=abc');

      expect(buttonByName(element, 'Newer').disabled).toBe(true);
      expect(buttonByName(element, 'Newest').disabled).toBe(true);
      expect(buttonByName(element, 'Older').disabled).toBe(false);
    });

    it('shows the newest page whole when going newer arrives at the newest short of a page, as it does when an entry delivered late took its place in time', async () => {
      list.mockReturnValueOnce(of(activityPage([FIRST], { older: 'o' }))).mockReturnValue(of(activityPage([FIRST, SECOND, THIRD], { older: 'older-cursor' })));
      const { element, address } = await open('/activity-log?after=abc');

      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
      await vi.waitFor(() => expect(rows(element)).toHaveLength(3));
      expect(list).toHaveBeenNthCalledWith(1, { limit: 50, after: 'abc' });
      expect(list).toHaveBeenLastCalledWith({ limit: 50 });
    });

    it('still offers the way back on an empty page reached from a cursor, which leads nowhere: a late entry moves pages under a cursor', async () => {
      list.mockReturnValue(of(activityPage([])));
      const { element, address } = await open('/activity-log?before=abc');
      expect(textOf(element.querySelector('erp-keyset-paginator .range') as Element)).toBe('No entries');
      expect(buttonByName(element, 'Older').disabled).toBe(true);
      expect(buttonByName(element, 'Newest').disabled).toBe(false);

      buttonByName(element, 'Newest').click();

      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
    });

    it('shows whatever page the server gives for a cursor, which need not be the one that was left: an entry delivered late takes its place in time', async () => {
      list.mockReturnValue(of(activityPage([FIRST, SECOND], { older: 'older-cursor' })));
      const { element, harness, address } = await open();
      list.mockReturnValue(of(activityPage([THIRD], { older: 'o2', newer: 'n2' })));
      buttonByName(element, 'Older').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log?before=older-cursor'));
      await vi.waitFor(() => expect(rows(element)).toHaveLength(1));

      // What lies above the cursor now holds an entry that was not there when the person left: the page that comes is not the one they left, and goes on.
      list.mockReturnValue(of(activityPage([FIRST, SECOND, activityItem({ id: 1500, activityDateTime: at(2026, 12, 9, 14, 0, 0) })], { older: 'older-cursor', newer: 'n3' })));
      buttonByName(element, 'Newer').click();

      await vi.waitFor(() => expect(address()).toBe('/activity-log?after=n2'));
      await vi.waitFor(() => expect(rows(element)).toHaveLength(3));
      harness.detectChanges();
      expect(buttonByName(element, 'Newer').disabled).toBe(false);
      expect(buttonByName(element, 'Older').disabled).toBe(false);
    });

    it('cannot go on from the last page', async () => {
      list.mockReturnValue(of(activityPage([SECOND], { newer: 'n' })));
      const { element } = await open('/activity-log?before=abc');

      expect(buttonByName(element, 'Older').disabled).toBe(true);
    });

    it('shows more or fewer rows when a size is chosen, from the newest page', async () => {
      const { element, address } = await open('/activity-log?before=abc');

      await chooseOption(element, '50', '100');

      await vi.waitFor(() => expect(address()).toBe('/activity-log?pageSize=100'));
    });

    it('starts again from the newest page when the server does not understand the cursor in the address', async () => {
      list.mockReturnValueOnce(throwError(() => new ApiError(400, 'activity.bad_cursor', 'That page does not exist.'))).mockReturnValue(of(activityPage([SECOND])));
      const { address } = await open('/activity-log?before=garbage');

      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
    });
  });

  describe('the filters', () => {
    it('searches, and says how many things narrow the list', async () => {
      const { element, address } = await open();
      const search = element.querySelector('erp-filter-bar input[type="search"]') as HTMLInputElement;

      search.value = 'ada';
      search.dispatchEvent(new Event('input', { bubbles: true }));
      search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));

      await vi.waitFor(() => expect(address()).toBe('/activity-log?q=ada'));
      await vi.waitFor(() => expect(textOf(element.querySelector('erp-filter-bar .count') as Element)).toBe('1 filter active'));
    });

    it.each([
      ['All modules', 'Settings', 'module=Settings'],
      ['All sections', 'Appearance', 'section=Appearance'],
      ['All records', 'Financial year', 'entity=FinancialYear'],
      ['All companies', 'Contoso', 'companyId=2'],
      ['All branches', 'Head office', 'branchId=11'],
      ['All periods', 'December 2026', 'financialPeriodId=301'],
    ])('narrows to one of the %s that is offered', async (all, option, parameter) => {
      const { element, address } = await open();

      await chooseOption(element, all, option);

      await vi.waitFor(() => expect(address()).toBe(`/activity-log?${parameter}`));
    });

    it('says what was chosen on the control, and offers everything again to go back to', async () => {
      const { element } = await open('/activity-log?module=Settings&companyId=2');

      const chips = [...element.querySelectorAll('erp-filter-bar erp-select')].map((select) => textOf(select));
      expect(chips).toContain('Settings');
      expect(chips).toContain('Contoso');
    });

    it('shows a value in the address that the list does not know as it is, so that a link to it says what it is', async () => {
      const { element } = await open('/activity-log?module=Payroll');

      expect([...element.querySelectorAll('erp-filter-bar erp-select')].map((select) => textOf(select))).toContain('Payroll');
    });

    it('narrows to the kinds of activity that are ticked, in words, as many as the person likes', async () => {
      const { element, address } = await open();
      const trigger = [...element.querySelectorAll<HTMLButtonElement>('erp-multi-select button[role="combobox"]')].find((found) => textOf(found).startsWith('All kinds')) as HTMLButtonElement;

      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));
      const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
      expect(options().map((option) => textOf(option))).toEqual(['Create', 'Update', 'Delete', 'Change active branch']);
      options()[0].click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log?activityType=Create'));
      options()[2].click();

      await vi.waitFor(() => expect(address()).toBe('/activity-log?activityType=Create&activityType=Delete'));
    });

    it('chooses every kind of activity with "Select all", which the address then says in full, and takes them off again with "Clear"', async () => {
      const { element, address } = await open();
      const trigger = [...element.querySelectorAll<HTMLButtonElement>('erp-multi-select button[role="combobox"]')].find((found) => textOf(found).startsWith('All kinds')) as HTMLButtonElement;

      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));
      const button = (name: string) => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container .actions button')].find((found) => textOf(found) === name) as HTMLButtonElement;

      button('Select all').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log?activityType=Create&activityType=Update&activityType=Delete&activityType=ChangeActiveBranch'));

      button('Clear').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
    });

    it('offers the branches and periods of the company that was chosen, which are not the working context\'s own', async () => {
      const { element } = await open('/activity-log?companyId=2');

      await vi.waitFor(() => expect(optionsFor).toHaveBeenCalledExactlyOnceWith(2));
      await chooseOption(element, 'All branches', 'Contoso Cambridge');
      await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/activity-log?companyId=2&branchId=21'));
    });

    it('does not ask for the lists of the company the person works in: it has them', async () => {
      await open('/activity-log?companyId=1');

      expect(optionsFor).not.toHaveBeenCalled();
    });

    it('narrows to a range of days, in one step, and clears it again', async () => {
      const { element, address } = await open();
      const range = element.querySelector('erp-date-range-picker') as HTMLElement;
      const choice = (name: string) => [...range.querySelectorAll<HTMLButtonElement>('.presets button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;

      choice('Last 7 days').click();
      await vi.waitFor(() => expect(address()).toMatch(/^\/activity-log\?from=\d{4}-\d{2}-\d{2}&to=\d{4}-\d{2}-\d{2}$/));
      await vi.waitFor(() => expect(textOf(element.querySelector('erp-filter-bar .count') as Element)).toBe('1 filter active'));

      choice('Clear').click();
      await vi.waitFor(() => expect(address()).toBe('/activity-log'));
    });

    it('puts everything back with "Clear filters", and keeps the size', async () => {
      const { element, address } = await open('/activity-log?pageSize=100&q=ada&module=Settings&activityType=Create');
      expect(textOf(element.querySelector('erp-filter-bar .count') as Element)).toBe('3 filters active');

      buttonByName(element, 'Clear filters').click();

      await vi.waitFor(() => expect(address()).toBe('/activity-log?pageSize=100'));
    });

    describe('the person', () => {
      it('is chosen from the people the platform has, by name, and goes into the address by their number', async () => {
        const { element, address } = await open();
        const field = element.querySelector('erp-lookup input') as HTMLInputElement;

        field.value = 'gra';
        field.dispatchEvent(new Event('input', { bubbles: true }));
        await vi.waitFor(() => expect(users.list).toHaveBeenCalledWith({ page: 1, pageSize: 10, search: 'gra', sortBy: 'displayName', sortDirection: 'asc' }), { timeout: 2000 });
        await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="option"]')).not.toBeNull());
        (document.querySelector('.cdk-overlay-container [role="option"]') as HTMLElement).click();

        await vi.waitFor(() => expect(address()).toBe('/activity-log?userId=7'));
      });

      it('is named, when the address has one, by asking for them', async () => {
        const { element } = await open('/activity-log?userId=7');

        await vi.waitFor(() => expect((element.querySelector('erp-lookup input') as HTMLInputElement).value).toBe('Grace Hopper'));
        expect(users.get).toHaveBeenCalledWith(7);
      });

      it('is not offered to a person who may not read people, and the log is still theirs to read', async () => {
        allowed = (code) => code !== 'administration.basic.users.user.view';
        const { element } = await open();

        expect(element.querySelector('erp-lookup')).toBeNull();
        expect(rows(element)).toHaveLength(3);
      });
    });
  });

  describe('opening things', () => {
    it('opens an entry in the modal over the list, from its words or from its row action, with the entry in the address', async () => {
      const { element, harness, router } = await open();

      const link = [...element.querySelectorAll('a')].find((found) => textOf(found).startsWith("Updated Company")) as HTMLAnchorElement;
      expect(link.getAttribute('href')).toBe('/activity-log?view=1002');
      link.click();
      await vi.waitFor(() => expect(router.url).toBe('/activity-log?view=1002'));
      harness.detectChanges();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 1002 }));

      buttonByName(element, 'View, entry 1003').click();
      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 1003 }));
    });

    it('opens the history of the record of a row in a modal, which reads it by its kind and its number', async () => {
      const { element } = await open();

      buttonByName(element, 'History of Company #1').click();

      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).not.toBeNull());
      expect(recordHistory).toHaveBeenCalledExactlyOnceWith('Company', '1');
      expect(textOf(document.querySelector('[role="dialog"]') as HTMLElement)).toContain('History of this record');
    });

    it('has no history to open for an entry that is not about a record', async () => {
      list.mockReturnValue(of(activityPage([activityItem({ id: 7, entity: null, recordId: null, activityType: 'Login', actionDescription: 'Signed in' })])));
      const { element } = await open();

      expect([...element.querySelectorAll('tbody button')].some((button) => button.getAttribute('aria-label')?.startsWith('History of'))).toBe(false);
    });
  });

  describe('delivery', () => {
    it('says at the top that a service is behind, so that what is not here yet is not taken for lost', async () => {
      sources.mockReturnValue(of([lateSource()]));
      const { element } = await open();

      await vi.waitFor(() => expect(textOf(element.querySelector('erp-activity-delivery-banner') as Element)).toContain('Identity has 12 events waiting (the oldest 8 minutes old). They will appear here when they arrive.'));
    });

    it('looks again at the services, and at the log, when Refresh is pressed', async () => {
      const { element } = await open();
      const before = [list.mock.calls.length, sources.mock.calls.length];

      buttonByName(element, 'Refresh').click();

      await vi.waitFor(() => expect(list.mock.calls.length).toBe(before[0] + 1));
      expect(sources.mock.calls.length).toBe(before[1] + 1);
    });
  });

  describe('its states', () => {
    it('says that nothing has been recorded when there is nothing and nothing narrows the list', async () => {
      list.mockReturnValue(of(activityPage([])));
      const { element } = await open();

      expect(textOf(element)).toContain('Nothing has been recorded yet');
    });

    it('says that no entry matches when the filters leave nothing, and how to get out of it', async () => {
      list.mockReturnValue(of(activityPage([])));
      const { element } = await open('/activity-log?q=zzz');

      expect(textOf(element)).toContain('No entry matches');
      expect(textOf(element)).toContain('Change the search or the filters, or clear them.');
    });

    it('says why it could not be loaded, with the rows of nothing else under it, and tries again', async () => {
      list.mockReturnValueOnce(throwError(() => new ApiError(0, 'network_error', 'The server cannot be reached. Check your connection and try again.'))).mockReturnValue(of(activityPage([SECOND])));
      const { element, harness } = await open();
      harness.detectChanges();

      await vi.waitFor(() => expect(textOf(element)).toContain('The server cannot be reached.'));
      expect(rows(element)).toHaveLength(0);

      buttonByName(element, 'Retry').click();
      await vi.waitFor(() => expect(rows(element)).toHaveLength(1));
    });

    it('has the range\'s own words under it when the first day is after the last', async () => {
      const { element } = await open('/activity-log?from=2026-12-31&to=2026-12-01');

      expect(textOf(element.querySelector('erp-date-range-picker') as Element)).toContain('The first day must not be after the last day.');
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    sources.mockReturnValue(of([lateSource()]));
    const { element } = await open();
    await vi.waitFor(() => expect(element.querySelector('erp-activity-delivery-banner erp-alert')).not.toBeNull());

    await expectNoAxeViolations(element);
  });
});
