import { addDays, addMonths, compareDates, daysBetween, daysInMonth, formatDate, isDateOnly, isLeapYear, isWithin, localDate, parseDate, rangeLabel, toDateOnly } from './dates';

describe('calendar dates, with no time zone in them', () => {
  describe('leap years and the length of a month', () => {
    it.each([
      [2024, true],
      [2026, false],
      [2000, true],
      [1900, false],
      [2100, false],
      [2400, true],
    ])('%i is a leap year: %s', (year, leap) => {
      expect(isLeapYear(year)).toBe(leap);
    });

    it.each([
      [2026, 1, 31],
      [2026, 2, 28],
      [2024, 2, 29],
      [1900, 2, 28],
      [2000, 2, 29],
      [2026, 4, 30],
      [2026, 6, 30],
      [2026, 9, 30],
      [2026, 11, 30],
      [2026, 12, 31],
    ])('%i-%i has %i days', (year, month, days) => {
      expect(daysInMonth(year, month)).toBe(days);
    });
  });

  describe('reading a date', () => {
    it.each(['2026-01-01', '2026-12-31', '2024-02-29', '0001-01-01', '9999-12-31'])('%s is a date', (value) => {
      expect(isDateOnly(value)).toBe(true);
    });

    it.each([
      '2026-02-29', // not a leap year
      '2026-13-01',
      '2026-00-10',
      '2026-04-31',
      '2026-1-1',
      '26-01-01',
      '2026/01/01',
      '2026-01-01T00:00:00Z',
      '0000-01-01',
      '',
      ' 2026-01-01',
    ])('"%s" is not', (value) => {
      expect(isDateOnly(value)).toBe(false);
    });

    it('is not a date when it is not even text', () => {
      expect([null, undefined, 20260101, new Date(0), {}].map(isDateOnly)).toEqual([false, false, false, false, false]);
    });

    it('splits a date into its parts and puts it back together', () => {
      expect(parseDate('2026-03-07')).toEqual({ year: 2026, month: 3, day: 7 });
      expect(toDateOnly({ year: 2026, month: 3, day: 7 })).toBe('2026-03-07');
      expect(toDateOnly({ year: 7, month: 11, day: 30 })).toBe('0007-11-30');
    });
  });

  describe('adding days', () => {
    it('goes on to the next day, month and year', () => {
      expect(addDays('2026-03-14', 1)).toBe('2026-03-15');
      expect(addDays('2026-01-31', 1)).toBe('2026-02-01');
      expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    });

    it('knows which February has a 29th', () => {
      expect(addDays('2024-02-28', 1)).toBe('2024-02-29');
      expect(addDays('2024-02-29', 1)).toBe('2024-03-01');
      expect(addDays('2026-02-28', 1)).toBe('2026-03-01');
      expect(addDays('2100-02-28', 1)).toBe('2100-03-01');
      expect(addDays('2000-02-28', 2)).toBe('2000-03-01');
    });

    it('goes back with a negative number, and stays where it is with zero', () => {
      expect(addDays('2026-01-01', -1)).toBe('2025-12-31');
      expect(addDays('2024-03-01', -1)).toBe('2024-02-29');
      expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
      expect(addDays('2026-03-01', 0)).toBe('2026-03-01');
    });

    it('goes a long way: a year and a leap year', () => {
      expect(addDays('2026-01-01', 365)).toBe('2027-01-01');
      expect(addDays('2024-01-01', 366)).toBe('2025-01-01');
      // A hundred years, 2100 not being a leap year among them.
      expect(addDays('2026-01-01', 36524)).toBe('2126-01-01');
      expect(addDays('1970-01-01', -719162)).toBe('0001-01-01');
    });

    it('is the end of a period when the next one starts the day after (no gap and no overlap)', () => {
      expect(addDays('2026-01-31', 1)).toBe('2026-02-01');
      expect(addDays('2026-06-30', 1)).toBe('2026-07-01');
    });

    it('refuses to leave the years a date can be written in, instead of writing something that is not a date', () => {
      expect(() => addDays('9999-12-31', 1)).toThrow(RangeError);
      expect(() => addDays('0001-01-01', -1)).toThrow(RangeError);
      expect(() => addDays('nonsense', 1)).toThrow(RangeError);
    });

    it('agrees with counting one day at a time over several years', () => {
      let date = '2023-12-25';
      for (let day = 0; day < 4 * 366; day++) {
        const next = addDays(date, 1);
        expect(isDateOnly(next)).toBe(true);
        expect(compareDates(date, next)).toBe(-1);
        expect(daysBetween(date, next)).toBe(1);
        date = next;
      }
      expect(date).toBe(addDays('2023-12-25', 4 * 366));
    });
  });

  describe('adding months', () => {
    it('keeps the day of the month', () => {
      expect(addMonths('2026-01-15', 1)).toBe('2026-02-15');
      expect(addMonths('2026-01-01', 12)).toBe('2027-01-01');
      expect(addMonths('2026-11-10', 3)).toBe('2027-02-10');
    });

    it('lands on the last day of a month that is too short', () => {
      expect(addMonths('2026-01-31', 1)).toBe('2026-02-28');
      expect(addMonths('2024-01-31', 1)).toBe('2024-02-29');
      expect(addMonths('2026-03-31', 1)).toBe('2026-04-30');
      expect(addMonths('2026-08-31', -2)).toBe('2026-06-30');
    });

    it('goes back across a year end', () => {
      expect(addMonths('2026-01-15', -1)).toBe('2025-12-15');
      expect(addMonths('2026-03-01', -14)).toBe('2025-01-01');
    });
  });

  describe('comparing', () => {
    it('counts the days between two dates, with a sign', () => {
      expect(daysBetween('2026-01-01', '2026-01-01')).toBe(0);
      expect(daysBetween('2026-01-01', '2026-12-31')).toBe(364);
      expect(daysBetween('2024-01-01', '2024-12-31')).toBe(365);
      expect(daysBetween('2026-03-01', '2026-02-01')).toBe(-28);
    });

    it('orders dates the way a calendar does', () => {
      expect(compareDates('2026-01-31', '2026-02-01')).toBe(-1);
      expect(compareDates('2026-02-01', '2026-02-01')).toBe(0);
      expect(compareDates('2027-01-01', '2026-12-31')).toBe(1);
    });

    it('says whether a date is within two ends, both of them included, and treats a missing end as no limit', () => {
      expect(isWithin('2026-06-15', '2026-01-01', '2026-12-31')).toBe(true);
      expect(isWithin('2026-01-01', '2026-01-01', '2026-12-31')).toBe(true);
      expect(isWithin('2026-12-31', '2026-01-01', '2026-12-31')).toBe(true);
      expect(isWithin('2025-12-31', '2026-01-01', '2026-12-31')).toBe(false);
      expect(isWithin('2027-01-01', '2026-01-01', '2026-12-31')).toBe(false);
      expect(isWithin('2027-01-01', '2026-01-01')).toBe(true);
      expect(isWithin('2025-01-01', null, '2026-12-31')).toBe(true);
      expect(isWithin('2025-01-01')).toBe(true);
    });
  });

  describe('writing a date for a person', () => {
    it('is short, as "1 Jan 2026", unless it is asked to be long', () => {
      expect(formatDate('2026-01-01')).toBe('1 Jan 2026');
      expect(formatDate('2026-01-01', 'short')).toBe('1 Jan 2026');
      expect(formatDate('2026-01-01', 'long')).toBe('1 January 2026');
      expect(formatDate('2026-09-30', 'short')).toBe('30 Sep 2026');
      expect(formatDate('2024-02-29', 'long')).toBe('29 February 2024');
    });

    it('does not write a leading zero, and writes every month', () => {
      const months = Array.from({ length: 12 }, (_, index) => formatDate(`2026-${String(index + 1).padStart(2, '0')}-05`));
      expect(months).toEqual(['5 Jan 2026', '5 Feb 2026', '5 Mar 2026', '5 Apr 2026', '5 May 2026', '5 Jun 2026', '5 Jul 2026', '5 Aug 2026', '5 Sep 2026', '5 Oct 2026', '5 Nov 2026', '5 Dec 2026']);
    });

    it('gives back what is not a date, so that one odd value does not break a list', () => {
      expect(formatDate('soon')).toBe('soon');
      expect(formatDate('')).toBe('');
    });

    it('says a stretch of time with the year once when it is the same', () => {
      expect(rangeLabel('2026-01-01', '2026-12-31')).toBe('1 Jan to 31 Dec 2026');
      expect(rangeLabel('2026-12-01', '2026-12-31')).toBe('1 Dec to 31 Dec 2026');
    });

    it('says both years when they differ, and one date for one day', () => {
      expect(rangeLabel('2026-07-01', '2027-06-30')).toBe('1 Jul 2026 to 30 Jun 2027');
      expect(rangeLabel('2026-12-31', '2026-12-31')).toBe('31 Dec 2026');
    });

    it('does not fail on what is not a date', () => {
      expect(rangeLabel('a', 'b')).toBe('a to b');
    });
  });

  describe('today', () => {
    it('is the date on the person\'s own calendar, whatever the moment is in UTC', () => {
      // 23:30 on 31 December in the browser's zone, built from parts: the answer cannot depend on where the tests run.
      expect(localDate(new Date(2026, 11, 31, 23, 30))).toBe('2026-12-31');
      expect(localDate(new Date(2027, 0, 1, 0, 5))).toBe('2027-01-01');
      expect(localDate(new Date(2024, 1, 29, 12, 0))).toBe('2024-02-29');
    });
  });
});
