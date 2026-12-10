import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { Alert, Button, RefreshButton, Timeline, TimelineDetail, type TimelineEvent } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { ActivityEventChanges } from './activity-event-changes';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityItem } from './activity-models';
import { entityLabel, presentActivity } from './activity-types';

/** How many entries a page of a person's activity holds. */
const PAGE_SIZE = 25;

/** An entry of what a person did, as the timeline draws it: what happened, with the record it was about under it. The person is not named: the tab is theirs. */
export function userEvent(item: ActivityItem): TimelineEvent {
  const { tone, icon } = presentActivity(item.activityType);
  const about = item.entity === null ? '' : [entityLabel(item.entity), item.recordId === null ? '' : `#${item.recordId}`].filter((part) => part !== '').join(' ');
  return { id: item.id, time: item.activityDateTime, title: item.actionDescription, description: about === '' ? undefined : about, icon, tone };
}

/**
 * What a person did, as a tab of their record (docs/adr/0015): their activity, newest first, a day at a time, a page at a time ("Older"), with "Show
 * changes" under each entry to see what it changed. It is for a person who may read the log, and it asks for nothing until its tab has been shown (the
 * tab creates its content then), and again only when "Refresh" is pressed. It is not part of Save: nothing in it can be changed.
 *
 * What was done to the person (their roles, their access) is in the history of the record; this is what they did.
 */
@Component({
  selector: 'erp-user-activity-tab',
  imports: [ActivityEventChanges, Alert, Button, RefreshButton, Timeline, TimelineDetail],
  templateUrl: './user-activity-tab.html',
  styleUrl: './user-activity-tab.scss',
})
export class UserActivityTab implements OnInit {
  private readonly api = inject(ActivityLogApi);

  readonly userId = input.required<number>();
  /** The person's name, for the words of the tab. */
  readonly userName = input.required<string>();

  /** What has come, newest first; nothing until the first page has. */
  private readonly items = signal<readonly ActivityItem[] | null>(null);
  protected readonly olderCursor = signal<string | null>(null);
  /** The first page, or a new first page, is on its way. */
  protected readonly loading = signal(false);
  protected readonly loadingMore = signal(false);
  protected readonly failure = signal<string | null>(null);
  /** Why the older entries could not be had, while the ones that came stay. */
  protected readonly moreFailure = signal<string | null>(null);

  protected readonly events = computed<readonly TimelineEvent[] | null>(() => this.items()?.map(userEvent) ?? null);

  /** The inputs are there now: read the newest page. */
  ngOnInit(): void {
    void this.load();
  }

  /** Reads the newest page again, in place of what is shown. */
  protected async load(): Promise<void> {
    this.loading.set(true);
    this.failure.set(null);
    this.moreFailure.set(null);
    try {
      const page = await firstValueFrom(this.api.userActivity(this.userId(), { limit: PAGE_SIZE }));
      this.items.set(page.items);
      this.olderCursor.set(page.olderCursor ?? null);
    } catch (error) {
      this.items.set(null);
      this.failure.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  /** Reads the page of older entries and puts it after the ones that are shown. */
  protected async older(): Promise<void> {
    const cursor = this.olderCursor();
    if (cursor === null || this.loadingMore()) {
      return;
    }

    this.loadingMore.set(true);
    this.moreFailure.set(null);
    try {
      const page = await firstValueFrom(this.api.userActivity(this.userId(), { limit: PAGE_SIZE, before: cursor }));
      // An entry that was delivered late takes its place in time, so a page of older entries may hold one that is on screen already: it is shown once.
      this.items.update((current) => {
        const shown = new Set((current ?? []).map((item) => item.id));
        return [...(current ?? []), ...page.items.filter((item) => !shown.has(item.id))];
      });
      this.olderCursor.set(page.olderCursor ?? null);
    } catch (error) {
      this.moreFailure.set(ApiError.from(error).message);
    } finally {
      this.loadingMore.set(false);
    }
  }
}
