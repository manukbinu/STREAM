import { formatDate, localDate, parseDate, toDateOnly, type DateOnly, type DateStyle } from '../forms/date-picker/dates';

// Instants: moments in time, such as the `2026-12-09T08:04:08+00:00` an API sends for when something happened. They are the other half of
// `dates.ts`, which is about calendar days with no time and no time zone. An instant is shown the way the person who reads it lives (their own
// time zone, in 24 hours), and the same moment in UTC is always at hand beside it, because the activity log is kept in UTC and a support
// person may be reading it from another country.

/** An ISO 8601 date and time: `2026-12-09T08:04`, with seconds, with a fraction of a second, with `Z` or an offset. A date alone is not an instant. */
const INSTANT = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:?\d{2})?$/;

const pad = (value: number): string => String(value).padStart(2, '0');

/** Whether `value` is written as an instant: what a screen turns into a time instead of showing the text as it is. */
export function isInstantText(value: unknown): value is string {
  return typeof value === 'string' && INSTANT.test(value) && toInstant(value) !== null;
}

/**
 * The moment `value` stands for: an ISO 8601 text, or a `Date`. Something that is not a moment is `null`, never an error: a list must not fail
 * to draw because of one odd value.
 *
 * The API (and PostgreSQL) write a fraction of a second up to seven digits long, which not every browser reads; it is cut to the three that a
 * `Date` keeps. A text with no offset means the person's own clock, as `Date` reads it.
 */
export function toInstant(value: string | Date | null | undefined): Date | null {
  if (value === null || value === undefined) {
    return null;
  }

  const moment = value instanceof Date ? new Date(value.getTime()) : new Date(value.replace(/(\.\d{3})\d+/, '$1'));
  return Number.isNaN(moment.getTime()) ? null : moment;
}

/** The calendar day of a moment in the person's own time zone: what "today" and "yesterday" are measured in. */
export function localDay(instant: Date): DateOnly {
  return localDate(instant);
}

/** The time of day in the person's time zone, in 24 hours: `13:30`, or `13:30:12` with seconds. */
export function localTime(instant: Date, seconds = false): string {
  const time = `${pad(instant.getHours())}:${pad(instant.getMinutes())}`;
  return seconds ? `${time}:${pad(instant.getSeconds())}` : time;
}

export interface InstantFormat {
  /** Say the seconds too. Default: no. */
  readonly seconds?: boolean;
  /** `short` is "9 Dec 2026", `long` "9 December 2026". Default: short. */
  readonly style?: DateStyle;
}

/** A moment as the person reads it: `9 Dec 2026, 13:30`, in their own time zone. */
export function formatInstant(instant: Date, { seconds = false, style = 'short' }: InstantFormat = {}): string {
  return `${formatDate(localDay(instant), style)}, ${localTime(instant, seconds)}`;
}

/** The same moment in UTC, with the seconds and the word that says so: `9 Dec 2026, 08:04:08 UTC`. */
export function formatInstantUtc(instant: Date, { seconds = true, style = 'short' }: InstantFormat = {}): string {
  const day = toDateOnly({ year: instant.getUTCFullYear(), month: instant.getUTCMonth() + 1, day: instant.getUTCDate() });
  const time = `${pad(instant.getUTCHours())}:${pad(instant.getUTCMinutes())}`;
  return `${formatDate(day, style)}, ${seconds ? `${time}:${pad(instant.getUTCSeconds())}` : time} UTC`;
}

/**
 * The first moment of a calendar day of the person's own (midnight, by their clock), and the last (one millisecond before the next midnight).
 * A day is not 24 hours long where the clocks change, which is why neither is worked out by adding hours.
 */
export function dayStart(day: DateOnly): Date | null {
  const parts = parseDate(day);
  return parts === null ? null : new Date(parts.year, parts.month - 1, parts.day);
}

export function dayEnd(day: DateOnly): Date | null {
  const parts = parseDate(day);
  return parts === null ? null : new Date(parts.year, parts.month - 1, parts.day + 1, 0, 0, 0, -1);
}
