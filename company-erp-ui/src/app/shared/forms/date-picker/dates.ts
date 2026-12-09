// Calendar dates with no time and no time zone: the `yyyy-MM-dd` strings that `<input type="date">` and the API both use.
//
// A financial year starts on a day, not at a moment, so nothing here ever asks what time it is or where the person is: a date is three
// numbers, and adding days to it is arithmetic on a day count. That is also why none of this touches `Date`'s time-zone rules, which would turn
// "1 January" into "31 December" for somebody west of Greenwich the moment a string went through `new Date()`.

/** A calendar date as `yyyy-MM-dd` ("2026-12-31"). Comparing two of them as strings puts them in date order. */
export type DateOnly = string;

export interface DateParts {
  readonly year: number;
  readonly month: number;
  readonly day: number;
}

export type DateStyle = 'long' | 'short';

const SHAPE = /^(\d{4})-(\d{2})-(\d{2})$/;

const MONTHS_LONG = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'] as const;
const MONTHS_SHORT = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'] as const;

const pad = (value: number, width: number): string => String(value).padStart(width, '0');

export function isLeapYear(year: number): boolean {
  return (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
}

/** How many days `month` (1 to 12) of `year` has. */
export function daysInMonth(year: number, month: number): number {
  return month === 2 ? (isLeapYear(year) ? 29 : 28) : [4, 6, 9, 11].includes(month) ? 30 : 31;
}

/** The parts of a real date: `2026-02-30` is not one, and neither is anything that is not written `yyyy-MM-dd`. */
export function parseDate(value: unknown): DateParts | null {
  const match = typeof value === 'string' ? SHAPE.exec(value) : null;
  if (match === null) {
    return null;
  }

  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
  return year >= 1 && month >= 1 && month <= 12 && day >= 1 && day <= daysInMonth(year, month) ? { year, month, day } : null;
}

export function isDateOnly(value: unknown): value is DateOnly {
  return parseDate(value) !== null;
}

export function toDateOnly({ year, month, day }: DateParts): DateOnly {
  return `${pad(year, 4)}-${pad(month, 2)}-${pad(day, 2)}`;
}

/** Days since 1970-01-01 (negative before it). The civil-calendar algorithm: no `Date`, so no time zone and no daylight saving. */
function toDayNumber({ year, month, day }: DateParts): number {
  const shifted = month <= 2 ? year - 1 : year;
  const era = Math.floor(shifted / 400);
  const yearOfEra = shifted - era * 400;
  const dayOfYear = Math.floor((153 * (month + (month > 2 ? -3 : 9)) + 2) / 5) + day - 1;
  const dayOfEra = yearOfEra * 365 + Math.floor(yearOfEra / 4) - Math.floor(yearOfEra / 100) + dayOfYear;
  return era * 146097 + dayOfEra - 719468;
}

function fromDayNumber(count: number): DateParts {
  const shifted = count + 719468;
  const era = Math.floor(shifted / 146097);
  const dayOfEra = shifted - era * 146097;
  const yearOfEra = Math.floor((dayOfEra - Math.floor(dayOfEra / 1460) + Math.floor(dayOfEra / 36524) - Math.floor(dayOfEra / 146096)) / 365);
  const dayOfYear = dayOfEra - (365 * yearOfEra + Math.floor(yearOfEra / 4) - Math.floor(yearOfEra / 100));
  const monthIndex = Math.floor((5 * dayOfYear + 2) / 153);
  const month = monthIndex < 10 ? monthIndex + 3 : monthIndex - 9;
  return { year: yearOfEra + era * 400 + (month <= 2 ? 1 : 0), month, day: dayOfYear - Math.floor((153 * monthIndex + 2) / 5) + 1 };
}

function required(value: DateOnly): DateParts {
  const parts = parseDate(value);
  if (parts === null) {
    throw new RangeError(`"${value}" is not a date written yyyy-MM-dd.`);
  }
  return parts;
}

function inRange(parts: DateParts): DateOnly {
  if (parts.year < 1 || parts.year > 9999) {
    throw new RangeError('The date is outside the years 0001 to 9999.');
  }
  return toDateOnly(parts);
}

/** The date `days` after `date` (before it, if negative). `addDays('2026-12-31', 1)` is `'2027-01-01'`. */
export function addDays(date: DateOnly, days: number): DateOnly {
  return inRange(fromDayNumber(toDayNumber(required(date)) + Math.trunc(days)));
}

/**
 * The date `months` after `date`, on the same day of the month, or on the last day of it when the month is too short:
 * `addMonths('2026-01-31', 1)` is `'2026-02-28'`.
 */
export function addMonths(date: DateOnly, months: number): DateOnly {
  const { year, month, day } = required(date);
  const index = year * 12 + (month - 1) + Math.trunc(months);
  const targetYear = Math.floor(index / 12);
  const targetMonth = (index % 12 + 12) % 12 + 1;
  return inRange({ year: targetYear, month: targetMonth, day: Math.min(day, daysInMonth(targetYear, targetMonth)) });
}

/** How many days from `from` to `to`: positive when `to` is later, zero for the same day. */
export function daysBetween(from: DateOnly, to: DateOnly): number {
  return toDayNumber(required(to)) - toDayNumber(required(from));
}

/** Negative when `a` is earlier than `b`, zero for the same day, positive when later. Works for any two valid dates, as they are written. */
export function compareDates(a: DateOnly, b: DateOnly): number {
  return a < b ? -1 : a > b ? 1 : 0;
}

/** Whether `date` lies on or between the two ends; an end that is left out (`null`) does not limit. */
export function isWithin(date: DateOnly, min?: DateOnly | null, max?: DateOnly | null): boolean {
  return (min == null || date >= min) && (max == null || date <= max);
}

/**
 * A date for a person to read, in English with the day first: `long` is "1 January 2026", `short` is "1 Jan 2026". Something that is not
 * a date is given back as it is, so a list never fails to draw because of one odd value.
 */
export function formatDate(date: DateOnly, style: DateStyle = 'short'): string {
  const parts = parseDate(date);
  if (parts === null) {
    return date;
  }

  const month = (style === 'long' ? MONTHS_LONG : MONTHS_SHORT)[parts.month - 1];
  return `${parts.day} ${month} ${parts.year}`;
}

/**
 * Two dates as the stretch of time between them: "1 Jan to 31 Dec 2026" (the year said once when it is the same), "1 Jul 2026 to 30 Jun 2027",
 * or just the one date when they are the same day.
 */
export function rangeLabel(start: DateOnly, end: DateOnly): string {
  const from = parseDate(start);
  const to = parseDate(end);
  if (from === null || to === null) {
    return `${start} to ${end}`;
  }
  if (start === end) {
    return formatDate(start);
  }
  if (from.year !== to.year) {
    return `${formatDate(start)} to ${formatDate(end)}`;
  }
  return `${from.day} ${MONTHS_SHORT[from.month - 1]} to ${formatDate(end)}`;
}

/** The calendar date of a moment in the browser's own time zone, which is what "today" means to the person looking at the screen. */
export function localDate(moment: Date): DateOnly {
  return toDateOnly({ year: moment.getFullYear(), month: moment.getMonth() + 1, day: moment.getDate() });
}
