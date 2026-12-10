import { dayEnd, dayStart, formatInstant, formatInstantUtc, isInstantText, localDay, localTime, toInstant } from './instants';

// The tests build their moments from the parts of the person's own clock, so they say the same in every time zone they are run in.
const local = (year: number, month: number, day: number, hours = 0, minutes = 0, seconds = 0): Date => new Date(year, month - 1, day, hours, minutes, seconds);

describe('instants', () => {
  describe('toInstant', () => {
    it('reads an ISO 8601 text with an offset', () => {
      expect(toInstant('2026-12-09T08:04:08Z')?.toISOString()).toBe('2026-12-09T08:04:08.000Z');
      expect(toInstant('2026-12-09T12:04:08+04:00')?.toISOString()).toBe('2026-12-09T08:04:08.000Z');
    });

    it('reads the long fraction of a second that the API and PostgreSQL write, keeping the milliseconds', () => {
      expect(toInstant('2026-12-09T08:04:08.1234567+00:00')?.toISOString()).toBe('2026-12-09T08:04:08.123Z');
      expect(toInstant('2026-12-09T08:04:08.5Z')?.toISOString()).toBe('2026-12-09T08:04:08.500Z');
    });

    it('reads a text with no offset as the person\'s own clock', () => {
      const moment = toInstant('2026-12-09T08:04:08');

      expect([moment?.getFullYear(), moment?.getMonth(), moment?.getDate(), moment?.getHours(), moment?.getMinutes()]).toEqual([2026, 11, 9, 8, 4]);
    });

    it('copies a Date, so that what is read cannot be changed from outside', () => {
      const original = new Date(0);
      const moment = toInstant(original);

      moment?.setFullYear(2000);

      expect(original.getTime()).toBe(0);
    });

    it.each([null, undefined, '', 'soon', '2026-13-45T99:99:99Z'])('takes %s for no moment, and never fails', (value) => {
      expect(toInstant(value)).toBeNull();
    });

    it('takes an invalid Date for no moment', () => {
      expect(toInstant(new Date(Number.NaN))).toBeNull();
    });
  });

  describe('isInstantText', () => {
    it.each(['2026-12-09T08:04', '2026-12-09T08:04:08', '2026-12-09T08:04:08Z', '2026-12-09T08:04:08.123456+00:00', '2026-12-09T08:04:08-0530'])('knows %s to be a moment', (text) => {
      expect(isInstantText(text)).toBe(true);
    });

    it.each(['2026-12-09', 'Tuesday', '08:04', '2026-12-09 08:04:08', '', 5, null, undefined, {}])('knows %s not to be one', (value) => {
      expect(isInstantText(value)).toBe(false);
    });

    it('does not take a date that is written like a moment and is not one', () => {
      expect(isInstantText('2026-13-45T99:99:99Z')).toBe(false);
    });
  });

  describe('the person\'s own clock', () => {
    it('gives the calendar day and the time of day in 24 hours, with the seconds when asked', () => {
      const moment = local(2026, 12, 9, 13, 5, 7);

      expect(localDay(moment)).toBe('2026-12-09');
      expect(localTime(moment)).toBe('13:05');
      expect(localTime(moment, true)).toBe('13:05:07');
    });

    it('writes midnight as 00:00 and the last minute of the day as 23:59', () => {
      expect(localTime(local(2026, 12, 9, 0, 0, 0))).toBe('00:00');
      expect(localTime(local(2026, 12, 9, 23, 59, 59))).toBe('23:59');
    });

    it('writes a moment as the day first, then the time', () => {
      const moment = local(2026, 12, 9, 13, 30, 12);

      expect(formatInstant(moment)).toBe('9 Dec 2026, 13:30');
      expect(formatInstant(moment, { seconds: true })).toBe('9 Dec 2026, 13:30:12');
      expect(formatInstant(moment, { style: 'long' })).toBe('9 December 2026, 13:30');
    });
  });

  describe('UTC', () => {
    it('writes the moment in UTC, with the seconds and the word that says so, whatever the person\'s own zone is', () => {
      const moment = new Date(Date.UTC(2026, 11, 9, 8, 4, 8));

      expect(formatInstantUtc(moment)).toBe('9 Dec 2026, 08:04:08 UTC');
      expect(formatInstantUtc(moment, { seconds: false })).toBe('9 Dec 2026, 08:04 UTC');
      expect(formatInstantUtc(moment, { style: 'long' })).toBe('9 December 2026, 08:04:08 UTC');
    });

    it('is the day of UTC, which can be another day than the person\'s own', () => {
      expect(formatInstantUtc(new Date(Date.UTC(2026, 0, 1, 0, 0, 0)))).toBe('1 Jan 2026, 00:00:00 UTC');
      expect(formatInstantUtc(new Date(Date.UTC(2026, 11, 31, 23, 59, 59)))).toBe('31 Dec 2026, 23:59:59 UTC');
    });
  });

  describe('the limits of a day', () => {
    it('starts a day at midnight of the person\'s own clock and ends it a millisecond before the next midnight', () => {
      const start = dayStart('2026-12-09');
      const end = dayEnd('2026-12-09');

      expect(start?.getTime()).toBe(local(2026, 12, 9).getTime());
      expect(end?.getTime()).toBe(local(2026, 12, 10).getTime() - 1);
      expect(localDay(end as Date)).toBe('2026-12-09');
    });

    it('ends the last day of a month and of a year on that day', () => {
      expect(localDay(dayEnd('2026-02-28') as Date)).toBe('2026-02-28');
      expect(localDay(dayEnd('2026-12-31') as Date)).toBe('2026-12-31');
    });

    it('is nothing for text that is not a real day', () => {
      expect(dayStart('2026-02-30')).toBeNull();
      expect(dayEnd('soon')).toBeNull();
    });
  });
});
