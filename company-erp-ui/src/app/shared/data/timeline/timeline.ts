import { NgTemplateOutlet } from '@angular/common';
import { Component, Directive, TemplateRef, booleanAttribute, computed, contentChild, inject, input, output } from '@angular/core';
import { Alert } from '../../components/alert/alert';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { Skeleton } from '../../components/skeleton/skeleton';
import { EmptyState } from '../../display/empty-state/empty-state';
import { localDate, type DateOnly } from '../../forms/date-picker/dates';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import { UI_TEXT } from '../../ui-text';
import { wholeNumber } from '../format';
import { dayHeading, groupByDay, type TimelineDay, type TimelineEvent } from './timeline-days';

let nextId = 0;

/** What the template of an event's details is given: `let-event` is the event. */
export interface TimelineDetailContext<E extends TimelineEvent = TimelineEvent> {
  readonly $implicit: E;
  readonly event: E;
}

/**
 * What is drawn under an event, as a template: `<ng-template erpTimelineDetail let-event>...</ng-template>`, written inside an `erp-timeline`. It
 * is drawn once for each event, with the event as `let-event`. What a timeline cannot know (a button that shows what the event changed, the
 * changes themselves) is the screen's to put there.
 */
@Directive({ selector: 'ng-template[erpTimelineDetail]' })
export class TimelineDetail {
  readonly template = inject<TemplateRef<TimelineDetailContext>>(TemplateRef);
}

/**
 * Things that happened, as a vertical list: a heading for each day, and under it each event with a marker, what happened, when, and who did it.
 * It is for a record's history and for what a person did. Flat, as everything that repeats is (docs/adr/0014).
 *
 * ```html
 * <erp-timeline label="History of the company" [events]="events()" [loading]="loading()" [error]="error()" (retry)="reload()">
 *   <ng-template erpTimelineDetail let-event> ... </ng-template>
 *   <erp-button erpTimelineMore (action)="older()">Older</erp-button>
 * </erp-timeline>
 * ```
 *
 *  - **Days.** Events are grouped by the calendar day they happened on in the person's own time zone, in the order they are given (newest first or
 *    oldest first: a new group starts when the day changes). The heading says "Today" and "Yesterday" for those two; the time of each event is in
 *    the person's own clock, with UTC for whoever points at it.
 *  - **Semantics.** A named group holding a heading and a list for each day. The marker and its tone are decoration: what kind of thing happened
 *    is in the title, never in a colour. `headingLevel` is where the day headings sit in the page's outline (3, below the title of a modal).
 *  - **States.** Loading with nothing yet shows placeholders as tall as events; loading with events keeps them (`aria-busy`). A failure is a
 *    message with Retry (`retry`), and nothing at all is an empty state with `emptyTitle` and `emptyDescription`.
 *  - **Slots.** `erpTimelineDetail` (above) draws under each event; `erpTimelineMore` is under the list, for the button that asks for older ones.
 *
 * `today` says what day today is, for the headings (default: the person's own today); a screen or a test that needs another says so.
 */
@Component({
  selector: 'erp-timeline',
  imports: [NgTemplateOutlet, Alert, Button, EmptyState, Icon, Skeleton, Tooltip],
  templateUrl: './timeline.html',
  styleUrl: './timeline.scss',
})
export class Timeline<E extends TimelineEvent = TimelineEvent> {
  protected readonly text = inject(UI_TEXT);
  private readonly uid = `erp-timeline-${nextId++}`;

  /** The events, in the order they are to be drawn. Nothing yet (a resource that has not answered) is no events. */
  readonly events = input.required<readonly E[] | null | undefined>();
  /** The name of the timeline, for a screen reader: "History of the company". */
  readonly label = input.required<string>();
  /** The events are on their way. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** Why the events could not be had, in a sentence for a person; `null` or nothing when there is no problem. */
  readonly error = input<string | null | undefined>(undefined);
  readonly emptyTitle = input<string | undefined>(undefined);
  readonly emptyDescription = input<string | undefined>(undefined);
  readonly emptyIcon = input<IconName>('history');
  /** The level of the day headings in the page's outline. */
  readonly headingLevel = input<2 | 3 | 4 | 5 | 6>(3);
  /** How many placeholder events a timeline that is loading for the first time shows. */
  readonly skeletonEvents = input(3, { transform: wholeNumber(3, 1) });
  /** What day it is, `yyyy-MM-dd`, for "Today" and "Yesterday". Default: the person's own today. */
  readonly today = input<DateOnly | null>(null);

  /** The person pressed Retry. The screen loads again. */
  readonly retry = output<void>();

  protected readonly detail = contentChild(TimelineDetail);

  protected readonly days = computed<readonly TimelineDay<E>[]>(() => groupByDay(this.events() ?? []));
  protected readonly hasEvents = computed(() => (this.events()?.length ?? 0) > 0);
  protected readonly showSkeleton = computed(() => this.loading() && !this.hasEvents() && !this.error());
  protected readonly showEmpty = computed(() => !this.loading() && !this.error() && !this.hasEvents());
  protected readonly placeholders = computed(() => Array.from({ length: this.skeletonEvents() }, (_, index) => index));
  private readonly currentDay = computed(() => this.today() ?? localDate(new Date()));

  protected headingOf(day: TimelineDay<E>): string {
    return dayHeading(day.day, this.currentDay(), this.text);
  }

  protected headingId(index: number): string {
    return `${this.uid}-day-${index}`;
  }

  protected toneOf(event: E): string {
    return event.tone ?? 'neutral';
  }
}
