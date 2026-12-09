import type { PeriodRef } from './working-context-api';

/** A period a person may work in: every one but a Draft, which has never been opened. A Closed or Locked one can be chosen, to be read. */
export const isSelectable = (period: Pick<PeriodRef, 'status'>): boolean => period.status !== 'draft';

/** The calendar date, in the browser's own time zone, of a moment: "today" to the person looking at the screen. `yyyy-MM-dd`. */
export function todayOf(moment: Date): string {
  const pad = (value: number, width: number) => String(value).padStart(width, '0');
  return `${pad(moment.getFullYear(), 4)}-${pad(moment.getMonth() + 1, 2)}-${pad(moment.getDate(), 2)}`;
}

/**
 * Of some periods, the one to start from, which is the one nearest to `today` on the side where work is usually done:
 * the one that contains it; else the latest that ended before it; else the earliest that starts after it.
 * (Dates are `yyyy-MM-dd`, so comparing them as text is comparing them as dates.)
 */
function nearestToToday(periods: readonly PeriodRef[], today: string): PeriodRef | null {
  const containing = periods.filter((period) => period.startDate <= today && today <= period.endDate);
  if (containing.length > 0) {
    return containing.reduce((best, period) => (period.startDate > best.startDate ? period : best));
  }

  const past = periods.filter((period) => period.endDate < today);
  if (past.length > 0) {
    return past.reduce((best, period) => (period.endDate > best.endDate ? period : best));
  }

  return periods.reduce<PeriodRef | null>((best, period) => (best === null || period.startDate < best.startDate ? period : best), null);
}

/**
 * The period to propose when a person chooses a year (the header offers it, and they can change it): of the open periods of that year, the one
 * nearest to today; and when none of the year is open, of the closed and locked ones that can still be read. A year with nothing a person may
 * work in has none (`null`). With no year, it is the same over every period there is.
 *
 * It is the header's own suggestion and not a rule: where the server resolves the context (at sign-in, or when the company changes) it uses its
 * own, which remembers what the person worked in last.
 */
export function proposePeriod(periods: readonly PeriodRef[], today: string, yearId: number | null = null): PeriodRef | null {
  const candidates = periods.filter((period) => isSelectable(period) && (yearId === null || period.yearId === yearId));
  const open = candidates.filter((period) => period.status === 'open');
  return nearestToToday(open.length > 0 ? open : candidates, today);
}
