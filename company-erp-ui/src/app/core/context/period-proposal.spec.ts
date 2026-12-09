import { isSelectable, proposePeriod, todayOf } from './period-proposal';
import type { PeriodRef } from './working-context-api';

const period = (id: number, yearId: number, startDate: string, endDate: string, status: PeriodRef['status']): PeriodRef => ({
  id,
  yearId,
  code: String(id),
  name: `Period ${id}`,
  startDate,
  endDate,
  status,
});

/** Every month of 2026, as periods 1 to 12 of year 1, and the last quarter of 2025 as periods 20 to 22 of year 0. */
const month = (number: number, status: PeriodRef['status']): PeriodRef => {
  const start = `2026-${String(number).padStart(2, '0')}-01`;
  const end = `2026-${String(number).padStart(2, '0')}-${[31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][number - 1]}`;
  return period(number, 1, start, end, status);
};
const OCT25 = period(20, 0, '2025-10-01', '2025-10-31', 'closed');
const NOV25 = period(21, 0, '2025-11-01', '2025-11-30', 'locked');
const DEC25 = period(22, 0, '2025-12-01', '2025-12-31', 'closed');

describe('which period to propose', () => {
  describe('today', () => {
    it('is the calendar date on the person\'s own clock, written yyyy-MM-dd', () => {
      expect(todayOf(new Date(2026, 0, 5, 23, 59))).toBe('2026-01-05');
      expect(todayOf(new Date(2026, 11, 31, 0, 0))).toBe('2026-12-31');
      expect(todayOf(new Date(2024, 1, 29, 12))).toBe('2024-02-29');
    });
  });

  describe('what can be chosen', () => {
    it.each([
      ['open', true],
      ['closed', true],
      ['locked', true],
      ['draft', false],
    ] as const)('%s: %s', (status, chosen) => {
      expect(isSelectable({ status })).toBe(chosen);
    });
  });

  describe('for a year', () => {
    const periods = Array.from({ length: 12 }, (_, index) => month(index + 1, index < 2 ? 'closed' : 'open'));

    it('is the open period that contains today', () => {
      expect(proposePeriod(periods, '2026-06-15', 1)?.id).toBe(6);
      expect(proposePeriod(periods, '2026-03-01', 1)?.id).toBe(3);
      expect(proposePeriod(periods, '2026-03-31', 1)?.id).toBe(3);
    });

    it('is the nearest open period behind today when the one that contains today is closed', () => {
      const june = periods.map((candidate) => (candidate.id === 6 ? { ...candidate, status: 'closed' as const } : candidate));

      expect(proposePeriod(june, '2026-06-15', 1)?.id).toBe(5);
    });

    it('is the first open period of a year that has not begun', () => {
      expect(proposePeriod(periods, '2025-06-15', 1)?.id).toBe(3);
    });

    it('is the last open period of a year that is over', () => {
      expect(proposePeriod(periods, '2027-02-01', 1)?.id).toBe(12);
    });

    it('does not take a period of another year', () => {
      const both = [...periods, OCT25, NOV25, DEC25];

      expect(proposePeriod(both, '2026-06-15', 0)?.id).toBe(22);
      expect(proposePeriod(both, '2026-06-15', 1)?.id).toBe(6);
    });

    it('is a closed or locked one that can be read when none of the year is open: the latest of a year that is over', () => {
      expect(proposePeriod([OCT25, NOV25, DEC25], '2026-06-15', 0)?.id).toBe(22);
    });

    it('is, for such a year that has not begun, the first of them', () => {
      expect(proposePeriod([OCT25, NOV25, DEC25], '2025-01-01', 0)?.id).toBe(20);
    });

    it('is one that contains today, even if it is closed, when nothing of the year is open', () => {
      expect(proposePeriod([OCT25, NOV25, DEC25], '2025-11-12', 0)?.id).toBe(21);
    });

    it('prefers an open period that is not today\'s to a closed one that is', () => {
      const mixed = [period(1, 1, '2026-01-01', '2026-01-31', 'open'), period(2, 1, '2026-02-01', '2026-02-28', 'closed')];

      expect(proposePeriod(mixed, '2026-02-10', 1)?.id).toBe(1);
    });

    it('is nothing for a year with nothing a person may work in: a Draft is not chosen', () => {
      const drafts = [month(1, 'draft'), month(2, 'draft')];

      expect(proposePeriod(drafts, '2026-01-15', 1)).toBeNull();
      expect(proposePeriod([], '2026-01-15', 1)).toBeNull();
      expect(proposePeriod(periods, '2026-01-15', 99)).toBeNull();
    });

    it('is the latest of two periods that contain today, if a company has overlapping ones (the database does not allow it, so this is only safety)', () => {
      const overlapping = [period(1, 1, '2026-01-01', '2026-03-31', 'open'), period(2, 1, '2026-03-01', '2026-03-31', 'open')];

      expect(proposePeriod(overlapping, '2026-03-15', 1)?.id).toBe(2);
    });
  });

  describe('with no year', () => {
    it('looks at every period there is', () => {
      const periods = [OCT25, NOV25, DEC25, ...Array.from({ length: 12 }, (_, index) => month(index + 1, 'open'))];

      expect(proposePeriod(periods, '2026-06-15')?.id).toBe(6);
    });

    it('is nothing when there is none', () => {
      expect(proposePeriod([], '2026-06-15')).toBeNull();
    });
  });
});
