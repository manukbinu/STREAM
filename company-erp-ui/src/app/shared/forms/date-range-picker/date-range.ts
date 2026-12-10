import type { ValidationErrors } from '@angular/forms';
import type { UiText } from '../../ui-text';
import { addDays, isDateOnly, type DateOnly } from '../date-picker/dates';

// The pure part of the date range picker: what a range is, the quick choices and what is wrong with a range.

/** A stretch of calendar days, both ends included. An end that is `null` is open: the range has no first day, or no last. */
export interface DateRange {
  readonly from: DateOnly | null;
  readonly to: DateOnly | null;
}

export const NO_RANGE: DateRange = { from: null, to: null };

export type RangePresetId = 'today' | 'last7' | 'last30' | 'month';

/** The words of the quick choices, as `UI_TEXT` has them. */
export type RangeWords = Pick<UiText, 'dateRangeToday' | 'dateRangeLast7Days' | 'dateRangeLast30Days' | 'dateRangeThisMonth'>;

export interface RangePreset {
  readonly id: RangePresetId;
  readonly label: string;
  readonly range: DateRange;
}

/** What a range is, from whatever a form holds: a day that is not one is no day, and what is not a range is none. */
export function normalizeRange(value: unknown): DateRange {
  if (typeof value !== 'object' || value === null) {
    return NO_RANGE;
  }

  const { from, to } = value as Record<string, unknown>;
  return { from: isDateOnly(from) ? from : null, to: isDateOnly(to) ? to : null };
}

export const sameRange = (a: DateRange, b: DateRange): boolean => a.from === b.from && a.to === b.to;

/** The first day of the month `day` is in. */
const firstOfMonth = (day: DateOnly): DateOnly => `${day.slice(0, 8)}01`;

/**
 * The quick choices, counted from `today`: today; the last 7 days and the last 30 (today and the days before it, so 7 days and 30 days, not 8 and
 * 31); and this month, from its first day to today.
 */
export function rangePresets(today: DateOnly, words: RangeWords): readonly RangePreset[] {
  return [
    { id: 'today', label: words.dateRangeToday, range: { from: today, to: today } },
    { id: 'last7', label: words.dateRangeLast7Days, range: { from: addDays(today, -6), to: today } },
    { id: 'last30', label: words.dateRangeLast30Days, range: { from: addDays(today, -29), to: today } },
    { id: 'month', label: words.dateRangeThisMonth, range: { from: firstOfMonth(today), to: today } },
  ];
}

/** Whether a range is what a quick choice stands for. */
export const presetIsActive = (preset: RangePreset, range: DateRange): boolean => sameRange(preset.range, range);

/** Whether the first day is after the last: both are there, and they are the wrong way round. A day is not after itself. */
export const isReversed = (range: DateRange): boolean => range.from !== null && range.to !== null && range.from > range.to;

/**
 * What is wrong with a range, as the errors a form control has: `date` when a day cannot be read (it is half typed, or it is not a day at all) and
 * `dateOrder` when the first day is after the last. Nothing is wrong with a range that is empty or open at one end.
 */
export function rangeErrors(value: unknown, unreadable: { readonly from: boolean; readonly to: boolean }): ValidationErrors | null {
  const ends = typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {};
  const absent = (day: unknown) => day === null || day === undefined || day === '';

  if (unreadable.from || unreadable.to || [ends['from'], ends['to']].some((day) => !absent(day) && !isDateOnly(day))) {
    return { date: true };
  }
  return isReversed(normalizeRange(ends)) ? { dateOrder: true } : null;
}
