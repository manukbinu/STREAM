import type { IconName } from '../../components/icon/icons';
import type { StatusTone } from '../../display/status-badge/status-badge';
import { addDays, formatDate, type DateOnly } from '../../forms/date-picker/dates';
import type { UiText } from '../../ui-text';
import { formatInstantUtc, localDay, localTime, toInstant } from '../instants';

/** One thing that happened, as the timeline is given it. */
export interface TimelineEvent {
  /** What tells one event from another, and keeps it as itself when the list changes. */
  readonly id: string | number;
  /** When it happened: an ISO 8601 text with an offset, as the API writes it. It is shown in the person's own time zone. */
  readonly time: string;
  /** What happened, in a sentence. */
  readonly title: string;
  /** More about it, under the title. */
  readonly description?: string;
  /** Who did it. */
  readonly actor?: string;
  /** A drawing in the marker. An event with none has a dot. */
  readonly icon?: IconName;
  /** The marker's tone: never the only thing that tells what kind of event it is, because the title says it too. */
  readonly tone?: StatusTone;
}

/** An event, with its time worked out. */
export interface TimelineEntry<E extends TimelineEvent = TimelineEvent> {
  readonly event: E;
  /** The time of day in the person's own time zone, with seconds; empty when the time is not one. */
  readonly time: string;
  /** For a `<time>` element: the moment as an ISO text. */
  readonly iso: string | null;
  /** The same moment in UTC, to point at. */
  readonly utc: string | null;
}

/** The events of one calendar day (the person's own), in the order they were given. */
export interface TimelineDay<E extends TimelineEvent = TimelineEvent> {
  /** The day, `yyyy-MM-dd`; empty for events whose time is not one. */
  readonly day: DateOnly | '';
  readonly entries: readonly TimelineEntry<E>[];
}

/**
 * Groups events by the calendar day they happened on, in the person's own time zone. It keeps the order it was given: a new group starts whenever
 * the day changes, so a list from the newest to the oldest and one from the oldest to the newest are each drawn in their own order.
 */
export function groupByDay<E extends TimelineEvent>(events: readonly E[]): readonly TimelineDay<E>[] {
  const days: { day: DateOnly | ''; entries: TimelineEntry<E>[] }[] = [];

  for (const event of events) {
    const moment = toInstant(event.time);
    const day = moment === null ? '' : localDay(moment);
    const entry: TimelineEntry<E> = {
      event,
      time: moment === null ? '' : localTime(moment, true),
      iso: moment?.toISOString() ?? null,
      utc: moment === null ? null : formatInstantUtc(moment),
    };

    const last = days.at(-1);
    if (last !== undefined && last.day === day) {
      last.entries.push(entry);
    } else {
      days.push({ day, entries: [entry] });
    }
  }

  return days;
}

/** What is written over a day: "Today, 10 Dec 2026", "Yesterday, 9 Dec 2026", or the day in full. */
export function dayHeading(day: DateOnly | '', today: DateOnly, words: Pick<UiText, 'timelineToday' | 'timelineYesterday'>): string {
  if (day === '') {
    return '';
  }

  const written = formatDate(day, 'long');
  if (day === today) {
    return `${words.timelineToday}, ${written}`;
  }
  return day === addDays(today, -1) ? `${words.timelineYesterday}, ${written}` : written;
}
