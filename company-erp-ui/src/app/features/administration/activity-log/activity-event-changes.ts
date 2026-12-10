import { Component, inject, input, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { Alert, Button, Skeleton } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { ActivityChanges } from './activity-changes';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityDetail } from './activity-models';

/**
 * The button under an event of a history, or of what a person did, that shows what the event changed, and what it shows: "Show changes" asks the
 * server for the entry (the lists carry no values, only what happened) the first time, and keeps the answer, and "Hide changes" puts it away. It is
 * the one way a record's history and a person's activity reach the old and new values, so that nobody has to leave the list they are reading.
 */
@Component({
  selector: 'erp-activity-event-changes',
  imports: [ActivityChanges, Alert, Button, Skeleton],
  template: `
    <erp-button size="sm" variant="ghost" [icon]="open() ? 'eye-off' : 'eye'" (action)="toggle()">{{ open() ? 'Hide changes' : 'Show changes' }}</erp-button>
    @if (open()) {
      <div class="changes" [attr.aria-busy]="entry() === null && failure() === null ? 'true' : null">
        @if (entry(); as detail) {
          <erp-activity-changes [entry]="detail" />
        } @else if (failure(); as message) {
          <erp-alert tone="danger" heading="The changes could not be loaded">
            {{ message }}
            <erp-button size="sm" icon="refresh-cw" (action)="load()">Try again</erp-button>
          </erp-alert>
        } @else {
          <span class="visually-hidden" role="status">Loading</span>
          <erp-skeleton width="100%" height="2.5rem" />
        }
      </div>
    }
  `,
  styles: `
    :host {
      display: grid;
      justify-items: start;
      gap: var(--erp-space-2);
      min-inline-size: 0;
    }

    .changes {
      justify-self: stretch;
      min-inline-size: 0;
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      overflow: hidden;
      clip-path: inset(50%);
      white-space: nowrap;
    }
  `,
})
export class ActivityEventChanges {
  private readonly api = inject(ActivityLogApi);

  /** The entry. */
  readonly id = input.required<number>();

  protected readonly open = signal(false);
  protected readonly entry = signal<ActivityDetail | null>(null);
  protected readonly failure = signal<string | null>(null);

  protected toggle(): void {
    this.open.update((open) => !open);
    if (this.open() && this.entry() === null) {
      void this.load();
    }
  }

  protected async load(): Promise<void> {
    this.failure.set(null);
    try {
      this.entry.set(await firstValueFrom(this.api.get(this.id())));
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    }
  }
}
