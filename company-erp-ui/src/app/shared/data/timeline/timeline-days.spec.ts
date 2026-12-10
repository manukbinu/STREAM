import { DEFAULT_UI_TEXT } from '../../ui-text';
import { dayHeading, groupByDay, type TimelineEvent } from './timeline-days';

// Moments are made from the parts of the person's own clock, so that the tests say the same in every time zone.
const at = (year: number, month: number, day: number, hours: number, minutes = 0, seconds = 0): string => new Date(year, month - 1, day, hours, minutes, seconds).toISOString();
const event = (id: number, time: string, extra: Partial<TimelineEvent> = {}): TimelineEvent => ({ id, time, title: `Event ${id}`, ...extra });

describe('groupByDay', () => {
  it('puts the events of one day together, in the order they were given', () => {
    const days = groupByDay([event(1, at(2026, 12, 9, 13, 30)), event(2, at(2026, 12, 9, 9, 0)), event(3, at(2026, 12, 9, 1, 0))]);

    expect(days).toHaveLength(1);
    expect(days[0].day).toBe('2026-12-09');
    expect(days[0].entries.map((entry) => entry.event.id)).toEqual([1, 2, 3]);
  });

  it('starts a new group when the day changes, whichever way the list runs', () => {
    const newestFirst = groupByDay([event(1, at(2026, 12, 10, 9)), event(2, at(2026, 12, 9, 23)), event(3, at(2026, 12, 9, 1)), event(4, at(2026, 12, 8, 12))]);
    expect(newestFirst.map((day) => [day.day, day.entries.length])).toEqual([
      ['2026-12-10', 1],
      ['2026-12-09', 2],
      ['2026-12-08', 1],
    ]);

    const oldestFirst = groupByDay([event(4, at(2026, 12, 8, 12)), event(3, at(2026, 12, 9, 1))]);
    expect(oldestFirst.map((day) => day.day)).toEqual(['2026-12-08', '2026-12-09']);
  });

  it('puts the time of day in the person\'s own clock, with the seconds, and keeps the moment for a time element and for UTC', () => {
    const [{ entries }] = groupByDay([event(1, at(2026, 12, 9, 13, 5, 7))]);

    expect(entries[0].time).toBe('13:05:07');
    expect(entries[0].iso).toBe(new Date(2026, 11, 9, 13, 5, 7).toISOString());
    expect(entries[0].utc).toMatch(/UTC$/);
  });

  it('keeps an event whose time is not one, in a group of its own with no day, rather than losing it', () => {
    const days = groupByDay([event(1, at(2026, 12, 9, 13)), event(2, 'sometime'), event(3, 'later')]);

    expect(days.map((day) => day.day)).toEqual(['2026-12-09', '']);
    expect(days[1].entries.map((entry) => [entry.event.id, entry.time, entry.iso, entry.utc])).toEqual([
      [2, '', null, null],
      [3, '', null, null],
    ]);
  });

  it('is nothing for no events', () => {
    expect(groupByDay([])).toEqual([]);
  });

  it('keeps what a screen put on its events (a screen draws more than the timeline knows of)', () => {
    const [{ entries }] = groupByDay([{ ...event(1, at(2026, 12, 9, 13)), entity: 'User' }]);

    expect((entries[0].event as { entity?: string }).entity).toBe('User');
  });
});

describe('dayHeading', () => {
  it('says today and yesterday, with the day', () => {
    expect(dayHeading('2026-12-10', '2026-12-10', DEFAULT_UI_TEXT)).toBe('Today, 10 December 2026');
    expect(dayHeading('2026-12-09', '2026-12-10', DEFAULT_UI_TEXT)).toBe('Yesterday, 9 December 2026');
  });

  it('says the other days in full', () => {
    expect(dayHeading('2026-12-08', '2026-12-10', DEFAULT_UI_TEXT)).toBe('8 December 2026');
    expect(dayHeading('2027-01-01', '2026-12-10', DEFAULT_UI_TEXT)).toBe('1 January 2027');
  });

  it('knows yesterday across a month and a year', () => {
    expect(dayHeading('2026-12-31', '2027-01-01', DEFAULT_UI_TEXT)).toBe('Yesterday, 31 December 2026');
    expect(dayHeading('2026-02-28', '2026-03-01', DEFAULT_UI_TEXT)).toBe('Yesterday, 28 February 2026');
  });

  it('says nothing over events that have no day', () => {
    expect(dayHeading('', '2026-12-10', DEFAULT_UI_TEXT)).toBe('');
  });
});
