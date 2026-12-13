import { DEFAULT_UI_TEXT } from '../../ui-text';
import { relativeTime } from './relative-time';

// Noon on the 12th of December 2026, in the time of whoever runs the test: every other moment is made from it, so that the days do not depend on the zone.
const NOW = new Date(2026, 11, 12, 12, 0, 0);
const ago = (milliseconds: number): string => new Date(NOW.getTime() - milliseconds).toISOString();
const MINUTE = 60_000;
const HOUR = 60 * MINUTE;

describe('relativeTime', () => {
  const say = (moment: string) => relativeTime(moment, NOW, DEFAULT_UI_TEXT);

  it('says "just now" for the last minute, and for a moment a little ahead of the clock', () => {
    expect(say(ago(0))).toBe('Just now');
    expect(say(ago(59_999))).toBe('Just now');
    expect(say(ago(-5 * MINUTE))).toBe('Just now');
  });

  it('counts minutes up to the hour', () => {
    expect(say(ago(MINUTE))).toBe('1 min ago');
    expect(say(ago(5 * MINUTE + 30_000))).toBe('5 min ago');
    expect(say(ago(59 * MINUTE + 59_000))).toBe('59 min ago');
  });

  it('counts hours up to the day', () => {
    expect(say(ago(HOUR))).toBe('1 h ago');
    expect(say(ago(3 * HOUR + 20 * MINUTE))).toBe('3 h ago');
    expect(say(ago(23 * HOUR + 59 * MINUTE))).toBe('23 h ago');
  });

  it('says "yesterday" for the day before, and the date for anything older', () => {
    expect(say(new Date(2026, 11, 11, 9, 0, 0).toISOString())).toBe('Yesterday');
    expect(say(new Date(2026, 11, 10, 23, 0, 0).toISOString())).toBe('10 Dec 2026');
    expect(say(new Date(2026, 10, 3, 9, 0, 0).toISOString())).toBe('3 Nov 2026');
  });

  it('gives back what is not a moment, as it is', () => {
    expect(say('soon')).toBe('soon');
  });

  it('says it in the words it is given', () => {
    expect(relativeTime(ago(5 * MINUTE), NOW, { ...DEFAULT_UI_TEXT, inboxMinutesAgo: 'il y a {count} min' })).toBe('il y a 5 min');
  });
});
