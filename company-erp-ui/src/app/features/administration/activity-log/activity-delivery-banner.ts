import { Component, DestroyRef, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Alert } from '@erp/ui';
import { ActivityLogApi } from './activity-log-api';
import { lateServices } from './delivery';

/** How often the banner looks again while the screen is open: often enough that it goes soon after a backlog has cleared, rarely enough to cost nothing. */
const LOOK_AGAIN_MS = 60_000;

/**
 * Says so when a service is behind in delivering its entries to the log (`GET sources`): "Identity has 12 events waiting (the oldest 8 minutes old).
 * They will appear here when they arrive." One warning holds a sentence for each service that is late, and is announced as it appears. Nothing is shown while every
 * service is up to date, while the answer has not come, and when it cannot be had: the list under it says what it needs to about its own failure, and a
 * banner that said "unknown" would be one more thing to read for nothing.
 *
 * It looks again once a minute while it is on the page, and `reload()` looks now (the screen's Refresh does).
 */
@Component({
  selector: 'erp-activity-delivery-banner',
  imports: [Alert],
  template: `
    @if (notices().length > 0) {
      <erp-alert tone="warning" heading="Some entries have not arrived yet">
        @for (notice of notices(); track notice.service) {
          <p class="notice">{{ notice.text }}</p>
        }
      </erp-alert>
    }
  `,
  styles: `
    :host {
      display: block;
      min-inline-size: 0;
    }

    .notice {
      margin: 0;
    }

    .notice + .notice {
      margin-block-start: var(--erp-space-2);
    }
  `,
})
export class ActivityDeliveryBanner {
  private readonly api = inject(ActivityLogApi);
  private readonly sources = rxResource({ stream: () => this.api.sources() });

  protected readonly notices = computed(() => (this.sources.hasValue() ? lateServices(this.sources.value()) : []));

  constructor() {
    const timer = setInterval(() => this.reload(), LOOK_AGAIN_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  /** Looks at the services now. */
  reload(): void {
    this.sources.reload();
  }
}
