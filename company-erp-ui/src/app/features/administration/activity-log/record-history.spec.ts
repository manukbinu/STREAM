import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityDetail, activityItem, at } from '../../../../testing/activity';
import { buttonByName, textOf } from '../../../../testing/dom';
import { ActivityLogApi } from './activity-log-api';
import type { RecordHistoryItem } from './activity-models';
import { canOpenHistory, historyEvent, openRecordHistory } from './record-history';

const HISTORY: readonly RecordHistoryItem[] = [
  { ...activityItem({ id: 1, activityDateTime: at(2026, 12, 1, 12, 0, 12), activityType: 'Create', actionDescription: "Created FinancialYear 'FY2026'", username: 'System', entity: 'FinancialYear', recordId: '41' }), changedProperties: [] },
  { ...activityItem({ id: 2, activityDateTime: at(2026, 12, 9, 12, 5, 0), activityType: 'OpenFinancialYear', actionDescription: "Opened the financial year 'FY2026'", entity: 'FinancialYear', recordId: '41' }), changedProperties: ['status'] },
  { ...activityItem({ id: 3, activityDateTime: at(2026, 12, 10, 9, 30, 0), activityType: 'Update', actionDescription: "Updated FinancialYear 'FY2026' (name, endDate)", entity: 'FinancialYear', recordId: '41' }), changedProperties: ['name', 'endDate'] },
];

describe('the history of a record', () => {
  const recordHistory = vi.fn();
  const get = vi.fn();

  beforeEach(() => {
    recordHistory.mockReset().mockReturnValue(of(HISTORY));
    get.mockReset().mockReturnValue(of(activityDetail({ id: 3, oldValues: { name: 'FY26' }, newValues: { name: 'FY2026' } })));
    TestBed.configureTestingModule({ providers: [{ provide: ActivityLogApi, useValue: { recordHistory, get } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

  async function open(name: string | null = 'FY2026') {
    const ref = openRecordHistory(TestBed.inject(ModalService), { entity: 'FinancialYear', recordId: '41', name });
    await vi.waitFor(() => expect(dialog().querySelector('erp-timeline')).not.toBeNull());
    return ref;
  }

  describe('the modal', () => {
    it('says what it is, and which record it is about, by its kind, its name and its number', async () => {
      await open();

      expect(textOf(dialog().querySelector('.title') as Element)).toBe('History of this record');
      expect(textOf(dialog())).toContain('Financial year “FY2026” #41');
    });

    it('says the record by its kind and number when nobody has its name', async () => {
      await open(null);

      expect(textOf(dialog())).toContain('Financial year #41');
    });

    it('reads the history by the kind of record and its number', async () => {
      await open();

      expect(recordHistory).toHaveBeenCalledExactlyOnceWith('FinancialYear', '41');
    });

    it('is a view, whose one button closes it', async () => {
      const ref = await open();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();

      buttonByName(dialog(), 'Close').click();

      await lastValueFrom(ref.closed, { defaultValue: undefined });
      expect(document.querySelector('[role="dialog"]')).toBeNull();
    });
  });

  describe('what it shows', () => {
    it('is each thing that was done, from the first to the last, with a heading for each day', async () => {
      await open();

      expect([...dialog().querySelectorAll('.title')].filter((title) => title.closest('erp-timeline') !== null).map((title) => textOf(title))).toEqual([
        "Created FinancialYear 'FY2026'",
        "Opened the financial year 'FY2026'",
        "Updated FinancialYear 'FY2026' (name, endDate)",
      ]);
      expect(dialog().querySelectorAll('erp-timeline .heading')).toHaveLength(3);
    });

    it('says who did each, and the properties that each changed, in words', async () => {
      await open();

      const events = [...dialog().querySelectorAll<HTMLElement>('erp-timeline .event')];
      expect(textOf(events[0].querySelector('.actor') as Element)).toBe('System');
      expect(textOf(events[1].querySelector('.actor') as Element)).toBe('ada');
      expect(events[0].querySelector('.description')).toBeNull();
      expect(textOf(events[1].querySelector('.description') as Element)).toBe('Changed: Status.');
      expect(textOf(events[2].querySelector('.description') as Element)).toBe('Changed: Name, End date.');
    });

    it('draws each with the drawing and the tone of its kind', async () => {
      await open();

      const events = [...dialog().querySelectorAll<HTMLElement>('erp-timeline .event')];
      expect(events.map((event) => event.getAttribute('data-tone'))).toEqual(['success', 'success', 'info']);
    });

    it('shows what an entry changed, in place, when "Show changes" is pressed under it', async () => {
      await open();
      const last = [...dialog().querySelectorAll<HTMLElement>('erp-timeline .event')][2];

      buttonByName(last, 'Show changes').click();

      await vi.waitFor(() => expect(last.querySelector('erp-diff-viewer')).not.toBeNull());
      expect(get).toHaveBeenCalledExactlyOnceWith(3);
      expect(textOf(last.querySelector('erp-diff-viewer') as Element)).toContain('FY2026');
    });

    it('says in words that nothing was recorded, when nothing was', async () => {
      recordHistory.mockReturnValue(of([]));
      await open();

      expect(textOf(dialog())).toContain('Nothing has been recorded about this record');
    });

    it('says when it is as long as the server sends, so that there may be more', async () => {
      recordHistory.mockReturnValue(of(Array.from({ length: 500 }, (_, index) => ({ ...HISTORY[1], id: index + 1 }))));
      await open();

      expect(textOf(dialog())).toContain('This is the longest history the server sends, so there may be more entries than these.');
    });

    it('does not say it for a history that fits', async () => {
      await open();

      expect(textOf(dialog())).not.toContain('longest history');
    });
  });

  describe('while it waits, and when it cannot', () => {
    it('says it is loading, with placeholders where the events will be', async () => {
      recordHistory.mockReturnValue(new Subject());
      await open();

      expect(dialog().querySelector('erp-timeline .placeholders')).not.toBeNull();
      expect(textOf(dialog().querySelector('erp-timeline .status') as Element)).toBe('Loading');
    });

    it('says why in the server\'s words, and tries again', async () => {
      recordHistory.mockReturnValueOnce(throwError(() => new ApiError(404, 'activity.not_found', 'That record has no history you may see.'))).mockReturnValue(of(HISTORY));
      await open();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('That record has no history you may see.'));

      buttonByName(dialog(), 'Retry').click();

      await vi.waitFor(() => expect(dialog().querySelectorAll('erp-timeline .event')).toHaveLength(3));
    });
  });

  describe('where it can be opened', () => {
    it('is over the page, or over the one modal that is open, and never over two', () => {
      expect(canOpenHistory(0)).toBe(true);
      expect(canOpenHistory(1)).toBe(false);
      expect(canOpenHistory(2)).toBe(false);
    });
  });

  describe('an entry as an event', () => {
    it('has what happened as its title, who did it as its actor, and the changed properties as its description', () => {
      expect(historyEvent(HISTORY[2])).toMatchObject({ id: 3, title: "Updated FinancialYear 'FY2026' (name, endDate)", actor: 'ada', description: 'Changed: Name, End date.', time: HISTORY[2].activityDateTime });
    });

    it('says the platform did it for an entry no person did, and has no description for one that names no property', () => {
      const event = historyEvent({ ...HISTORY[0], username: null, changedProperties: [] });

      expect(event.actor).toBe('System');
      expect(event.description).toBeUndefined();
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open();
    buttonByName(dialog(), 'Show changes').click();
    await vi.waitFor(() => expect(dialog().querySelector('erp-diff-viewer')).not.toBeNull());

    await expectNoAxeViolations(dialog());
  });
});
