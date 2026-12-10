import { Component, Injector, computed, inject, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { Button, FormActions, ModalFooter, ModalService, Timeline, TimelineDetail, humanize, injectModal, type ModalRef, type TimelineEvent } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { changedPropertiesText } from './activity-context';
import { ActivityEventChanges } from './activity-event-changes';
import { ActivityLogApi } from './activity-log-api';
import type { RecordHistoryItem } from './activity-models';
import { recordText } from './activity-names';
import { entityLabel, presentActivity } from './activity-types';

/** What the history of a record is opened with: the kind of record, its id, and its name when the screen has it. */
export interface RecordHistoryData {
  readonly entity: string;
  readonly recordId: string;
  readonly name: string | null;
}

/** The longest history the server sends; one that is that long may have more behind it. */
const SERVER_LIMIT = 500;

/** An entry of a history, as the timeline draws it: what happened, when, and who did it, with a drawing and a tone for the kind of thing it was. */
export function historyEvent(item: RecordHistoryItem): TimelineEvent {
  const { tone, icon } = presentActivity(item.activityType);
  return {
    id: item.id,
    time: item.activityDateTime,
    title: item.actionDescription,
    description: changedPropertiesText(item.changedProperties, humanize) || undefined,
    actor: item.username ?? 'System',
    icon,
    tone,
  };
}

/**
 * What was done to one record, from the first thing to the last, in a modal: a timeline with a day heading for each day, the words of each entry, who
 * did it, and what it changed. Under each entry "Show changes" brings up its old and new values in place, so that nobody has to leave the history they
 * are reading. It is what a record's own screen offers as "History", and what a row of the activity log offers on its record.
 *
 * It reads what it shows itself, so it opens at once and says that it is loading; a failure is its words and a way to try again. It is a view: its one
 * button closes it.
 */
@Component({
  selector: 'erp-record-history',
  imports: [ActivityEventChanges, Button, FormActions, ModalFooter, Timeline, TimelineDetail],
  template: `
    <erp-timeline
      [label]="'History of ' + title()"
      [events]="events()"
      [loading]="loading()"
      [error]="failure()"
      emptyTitle="Nothing has been recorded about this record"
      emptyDescription="Entries are kept from the moment the platform began to write them, and only for what a person may see."
      (retry)="load()"
    >
      <ng-template erpTimelineDetail let-event><erp-activity-event-changes [id]="event.id" /></ng-template>
    </erp-timeline>

    @if (mayHaveMore()) {
      <p class="note">This is the longest history the server sends, so there may be more entries than these.</p>
    }

    <ng-template erpModalFooter>
      <erp-form-actions class="actions">
        <erp-button variant="primary" (action)="modal.requestClose()">Close</erp-button>
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
      min-inline-size: 0;
    }

    .actions {
      flex: 1;
    }

    .note {
      margin: var(--erp-space-4) 0 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class RecordHistory {
  private readonly api = inject(ActivityLogApi);
  protected readonly modal = injectModal<RecordHistoryData, void>();

  private readonly items = signal<readonly RecordHistoryItem[] | null>(null);
  protected readonly loading = signal(true);
  protected readonly failure = signal<string | null>(null);

  protected readonly title = computed(() => recordText(entityLabel(this.modal.data.entity).toLowerCase(), this.modal.data.name, this.modal.data.recordId));
  protected readonly events = computed<readonly TimelineEvent[] | null>(() => this.items()?.map(historyEvent) ?? null);
  protected readonly mayHaveMore = computed(() => (this.items()?.length ?? 0) >= SERVER_LIMIT);

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.failure.set(null);
    try {
      this.items.set(await firstValueFrom(this.api.recordHistory(this.modal.data.entity, this.modal.data.recordId)));
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }
}

/**
 * Opens the history of a record over whatever is on screen. It is a modal over a modal at most once: a screen that is itself in a second modal (a
 * period opened from its year) cannot offer it, and asks `canOpenHistory` first.
 */
export function openRecordHistory(modals: ModalService, record: { readonly entity: string; readonly recordId: string; readonly name?: string | null }, injector?: Injector): ModalRef<void, RecordHistoryData> {
  const name = record.name ?? null;
  return modals.open<RecordHistory, void, RecordHistoryData>(RecordHistory, {
    title: 'History of this record',
    description: 'What was done to it, from the first thing to the last, and by whom.',
    recordLabel: recordText(entityLabel(record.entity), name, record.recordId),
    mode: 'view',
    size: 'lg',
    injector,
    data: { entity: record.entity, recordId: record.recordId, name },
  });
}

/** Whether a history can be opened from a modal at this depth: over the page, or over the one modal that is open, but not over two. */
export const canOpenHistory = (modalLevel: number): boolean => modalLevel === 0;
