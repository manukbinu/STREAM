import type { UiText } from '../../ui-text';
import { fillText } from '../../data/format';
import { localDay, toInstant } from '../../data/instants';
import { daysBetween, formatDate } from '../../forms/date-picker/dates';

/** The words of the library that say how long ago something was: a subset of `UiText`, so that a test or a screen can give just these. */
export type RelativeWords = Pick<UiText, 'inboxJustNow' | 'inboxMinutesAgo' | 'inboxHoursAgo' | 'inboxYesterday'>;

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;

/**
 * How long ago a moment was, as a person says it: "Just now", "5 min ago", "3 h ago", "Yesterday", and for anything older the date ("9 Dec 2026"), in
 * their own time. A moment in the future (a clock that is a little ahead) is "just now". Something that is not a moment is given back as it is.
 */
export function relativeTime(moment: string, now: Date, words: RelativeWords): string {
  // The API writes a fraction of a second up to seven digits long, which not every browser reads: `toInstant` copes with that.
  const then = toInstant(moment);
  if (then === null) {
    return moment;
  }

  const elapsed = now.getTime() - then.getTime();
  if (elapsed < MINUTE) {
    return words.inboxJustNow;
  }
  if (elapsed < HOUR) {
    return fillText(words.inboxMinutesAgo, { count: Math.floor(elapsed / MINUTE) });
  }
  if (elapsed < 24 * HOUR) {
    return fillText(words.inboxHoursAgo, { count: Math.floor(elapsed / HOUR) });
  }

  const day = localDay(then);
  return daysBetween(day, localDay(now)) === 1 ? words.inboxYesterday : formatDate(day);
}
