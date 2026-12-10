import { TestBed } from '@angular/core/testing';
import { WorkingContextStore } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityDetail, activityItem, at } from '../../../../testing/activity';
import { buttonByName, textOf } from '../../../../testing/dom';
import { ActivityEntryView } from './activity-entry-view';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityDetail } from './activity-models';
import { activityEntryModal } from './activity-entry-modal';

describe('ActivityEntryView', () => {
  const recordHistory = vi.fn();
  const get = vi.fn();
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    recordHistory.mockReset().mockReturnValue(of([activityItem()]));
    get.mockReset().mockReturnValue(of(activityDetail()));
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        { provide: ActivityLogApi, useValue: { recordHistory, get } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: WorkingContextStore, useValue: { view: () => ({ periods: [{ id: 301, label: 'December 2026' }] }) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialogs = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')];
  const dialog = () => dialogs()[0];

  async function open(entry: ActivityDetail = activityDetail()) {
    const ref = TestBed.inject(ModalService).open<ActivityEntryView, void, RecordModalData<ActivityDetail>>(ActivityEntryView, {
      title: 'Activity entry',
      mode: 'view',
      size: 'lg',
      data: { id: entry.id, record: entry },
    });
    await vi.waitFor(() => expect(dialog().querySelector('erp-description-list')).not.toBeNull());
    return ref;
  }

  /** What a fact says: its words, or "(none)" for the dash that a fact with nothing to say shows. */
  const fact = (label: string) => {
    const term = [...dialog().querySelectorAll('dt')].find((candidate) => candidate.textContent?.trim() === label);
    const value = term?.closest('.group')?.querySelector('dd');
    return textOf(value?.querySelector('.text') as Element) + textOf(value?.querySelector('.content') as Element) || '(none)';
  };

  describe('what happened', () => {
    it('says it in words, with the kind of thing it was, and when, in the person\'s own time and in UTC', async () => {
      await open();

      expect(fact('Description')).toBe("Updated Company 'Northwind Traders' (name, email)");
      expect(fact('Kind')).toBe('Update');
      expect(fact('When')).toMatch(/^9 December 2026, 13:30:12 \d{1,2} \w+ \d{4}, \d{2}:\d{2}:\d{2} UTC$/);
      expect(dialog().querySelector('time')?.getAttribute('datetime')).toBe(at(2026, 12, 9, 13, 30, 12));
    });

    it('says who did it with their id, and the service that wrote it', async () => {
      await open();

      expect(fact('Who')).toBe('ada (user 1108)');
      expect(fact('Raised by')).toBe('Administration');
    });

    it('says the platform did it when no person did', async () => {
      await open(activityDetail({ userId: null, username: null }));

      expect(fact('Who')).toBe('System');
    });
  });

  describe('where it was, and what it is about', () => {
    it('names the company, the branch and the period it is filed under, and the area and the record', async () => {
      await open();

      expect(fact('Company')).toBe('Northwind Traders');
      expect(fact('Branch')).toBe('Head office');
      expect(fact('Financial period')).toBe('December 2026');
      expect(fact('Area')).toBe('Administration › Basic');
      expect(fact('Record')).toContain('Company “Northwind Traders” #1');
    });

    it('goes by the id where nobody knows the name', async () => {
      await open(activityDetail({ companyName: null, branchName: null, financialPeriodId: 999, financialPeriodName: null }));

      expect(fact('Company')).toBe('#1');
      expect(fact('Branch')).toBe('#11');
      expect(fact('Financial period')).toBe('#999');
    });

    it('says nothing is set for what the entry is not about', async () => {
      await open(activityDetail({ companyId: null, companyName: null, branchId: null, branchName: null, financialPeriodId: null, financialPeriodName: null, entity: null, recordId: null, module: null, section: null }));

      for (const label of ['Company', 'Branch', 'Financial period', 'Area', 'Record']) {
        expect(fact(label)).toBe('(none)');
      }
      expect(() => buttonByName(dialog(), 'History of this record')).toThrow();
    });
  });

  describe('what changed', () => {
    it('shows the old and the new values side by side', async () => {
      await open();

      const diff = dialog().querySelector('erp-diff-viewer') as HTMLElement;
      expect(textOf(diff)).toContain('office@northwind.test');
      expect(textOf(diff)).toContain('accounts@northwind.test');
      expect(textOf(diff)).toContain('Changed');
    });

    it('says "from … to …" for a change of where the person works, with the names of both', async () => {
      await open(
        activityDetail({
          activityType: 'ChangeActiveBranch',
          oldValues: { companyId: 1, branchId: 11 },
          newValues: { companyId: 1, branchId: 12 },
          additionalMetadata: {
            label: "'Northwind Traders' / 'Dubai Marina'",
            labels: { record: "'Northwind Traders' / 'Dubai Marina'", company: 'Northwind Traders', branch: 'Dubai Marina' },
            old: { companyId: 1, company: 'Northwind Traders', branchId: 11, branch: 'Head office', financialYearId: 41, financialYear: 'FY2026', financialPeriodId: 301, financialPeriod: 'December 2026' },
            new: { companyId: 1, company: 'Northwind Traders', branchId: 12, branch: 'Dubai Marina', financialYearId: 41, financialYear: 'FY2026', financialPeriodId: 301, financialPeriod: 'December 2026' },
          },
        }),
      );

      const diff = dialog().querySelector('erp-diff-viewer') as HTMLElement;
      expect([...diff.querySelectorAll('.head span')].map((heading) => heading.textContent)).toEqual(['Property', 'From', 'To']);
      expect(textOf(diff)).toContain('Head office');
      expect(textOf(diff)).toContain('Dubai Marina');
      expect(textOf(diff)).toContain('Unchanged');
    });

    it('says "from … to …" with nothing to come from for the first choice a person made', async () => {
      await open(
        activityDetail({
          activityType: 'ChangeActiveCompany',
          oldValues: null,
          newValues: { companyId: 1, branchId: 11, financialPeriodId: 301 },
          additionalMetadata: { old: null, new: { companyId: 1, company: 'Northwind Traders', branchId: 11, branch: 'Head office', financialYearId: 41, financialYear: 'FY2026', financialPeriodId: 301, financialPeriod: 'December 2026' } },
        }),
      );

      const diff = dialog().querySelector('erp-diff-viewer') as HTMLElement;
      expect([...diff.querySelectorAll('.head span')].map((heading) => heading.textContent)).toEqual(['Property', 'From', 'To']);
      expect(textOf(diff)).toContain('Northwind Traders');
      expect(textOf(diff)).toContain('Added');
    });

    it('says the reason the entry was written with', async () => {
      await open(activityDetail({ activityType: 'ReopenFinancialYear', additionalMetadata: { label: 'FY2026', reason: 'The auditors found a mistake.' } }));

      expect(textOf(dialog())).toContain('Reason The auditors found a mistake.');
    });

    it('says that no values were recorded for an entry that has none', async () => {
      await open(activityDetail({ activityType: 'Login', oldValues: null, newValues: null }));

      expect(textOf(dialog())).toContain('No values were recorded.');
    });

    it('puts the words the writer gave for an id where the id would be', async () => {
      await open(
        activityDetail({
          activityType: 'ChangeUserRole',
          oldValues: { roleId: 3 },
          newValues: { roleId: 5 },
          additionalMetadata: { label: 'Ada', labels: { record: 'Ada', values: { roleId: { '3': 'Viewer', '5': 'Accountant' } } } },
        }),
      );

      expect(textOf(dialog().querySelector('erp-diff-viewer') as HTMLElement)).toContain('Accountant (5)');
    });
  });

  describe('the technical details', () => {
    it('are shut, and have the request, the correlation, the address, the browser, the device and the event', async () => {
      await open();

      const details = dialog().querySelector('erp-disclosure details') as HTMLDetailsElement;
      expect(details.open).toBe(false);
      expect(details.querySelector('summary')?.textContent?.trim()).toBe('Technical details');
      for (const [label, value] of [
        ['Request id', 'req-42'],
        ['Correlation id', 'corr-8f2a-91'],
        ['IP address', '10.0.0.7'],
        ['Browser', 'Chrome 140 on macOS'],
        ['Device', 'Desktop'],
        ['Event id', '0197f2a0-0000-7000-8000-000000000001'],
      ]) {
        expect(fact(label)).toBe(value);
      }
    });
  });

  describe('the history of the record', () => {
    it('opens over the entry, and shows what was done to the record', async () => {
      await open();

      buttonByName(dialog(), 'History of this record').click();

      await vi.waitFor(() => expect(dialogs()).toHaveLength(2));
      expect(recordHistory).toHaveBeenCalledExactlyOnceWith('Company', '1');
      await vi.waitFor(() => expect(textOf(dialogs()[1])).toContain("Updated Company 'Northwind Traders'"));
    });

    it('is not offered to a person who may not read the log', async () => {
      allowed = () => false;
      await open();

      expect(() => buttonByName(dialog(), 'History of this record')).toThrow();
    });

    it('is not offered from the second modal over the page, which cannot have another over it', async () => {
      const modals = TestBed.inject(ModalService);
      const first = activityDetail({ id: 1 });
      modals.open<ActivityEntryView, void, RecordModalData<ActivityDetail>>(ActivityEntryView, { title: 'First', mode: 'view', size: 'lg', data: { id: first.id, record: first } });
      await vi.waitFor(() => expect(dialogs()).toHaveLength(1));
      const second = activityDetail({ id: 2 });
      modals.open<ActivityEntryView, void, RecordModalData<ActivityDetail>>(ActivityEntryView, { title: 'Second', mode: 'view', size: 'lg', data: { id: second.id, record: second } });
      await vi.waitFor(() => expect(dialogs()).toHaveLength(2));

      expect([...dialogs()[0].querySelectorAll('button')].some((button) => button.textContent?.includes('History of this record'))).toBe(true);
      expect([...dialogs()[1].querySelectorAll('button')].some((button) => button.textContent?.includes('History of this record'))).toBe(false);
    });
  });

  describe('closing', () => {
    it('has one button, Close, which closes it without a question: there is nothing to lose', async () => {
      const ref = await open();
      expect(buttonByName(dialog(), 'Close')).toBeTruthy();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();

      buttonByName(dialog(), 'Close').click();

      await lastValueFrom(ref.closed, { defaultValue: undefined });
      expect(dialogs()).toHaveLength(0);
    });
  });

  describe('its definition', () => {
    it('opens it read-only, with the entry\'s number and its kind in the header', () => {
      const header = activityEntryModal.header('view', activityDetail({ id: 1234, activityType: 'ReopenFinancialYear' }));

      expect(header).toMatchObject({ title: 'Activity entry', recordLabel: '#1234', status: { label: 'Reopen financial year', tone: 'warning' } });
      expect(activityEntryModal.header('view', null).recordLabel).toBeUndefined();
      expect(activityEntryModal.size).toBe('lg');
    });

    it('reads the entry by its id before it opens', async () => {
      const record = await TestBed.runInInjectionContext(() => lastValueFrom(activityEntryModal.load(1001)));

      expect(get).toHaveBeenCalledExactlyOnceWith(1001);
      expect(record.id).toBe(1001);
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open();
    await expectNoAxeViolations(dialog());

    (dialog().querySelector('summary') as HTMLElement).click();
    (dialog().querySelector('details') as HTMLDetailsElement).open = true;
    await expectNoAxeViolations(dialog());
  });
});
