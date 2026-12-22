import { Component, computed, input } from '@angular/core';
import { DescriptionItem, DescriptionList, formatDate } from '@erp/ui';
import { itemWords, versionName, type QuotationVersion } from './quotation-models';

/**
 * What one version asked the supplier beside its items: the message, the day to reply by, the currency and the delivery terms, and, for a revision, what it asks differently from the version
 * before. It is only read: what was asked never changes, and asking anew is the next revision.
 */
@Component({
  selector: 'erp-quotation-asked',
  imports: [DescriptionItem, DescriptionList],
  template: `
    @if (differences().length > 0) {
      <section>
        <h3 class="heading">{{ differencesTitle() }}</h3>
        <ul class="list">
          @for (words of differences(); track $index) {
            <li>{{ words }}</li>
          }
        </ul>
      </section>
    }

    <erp-description-list>
      <erp-description-item label="Subject" [value]="version().subject" />
      <erp-description-item label="Reply by" [value]="replyBy()" />
      <erp-description-item label="Currency" [value]="version().currency" />
      <erp-description-item label="Delivery terms" [value]="version().deliveryTerms" />
    </erp-description-list>

    @if (version().body; as message) {
      <section>
        <h3 class="heading">Message</h3>
        <p class="message">{{ message }}</p>
      </section>
    } @else {
      <p class="note">{{ version().number === 0 ? 'No message went to this supplier from here.' : 'There is no message with this version.' }}</p>
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-4);
      min-inline-size: 0;
    }

    .heading {
      margin: 0 0 var(--erp-space-2);
      font-size: var(--erp-font-size-md);
      font-weight: var(--erp-font-weight-semibold);
    }

    .list {
      margin: 0;
      padding-inline-start: var(--erp-space-4);
    }

    /* The words as they were written, a line to a line, and never wider than the window. */
    .message {
      margin: 0;
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class QuotationAsked {
  readonly version = input.required<QuotationVersion>();

  protected readonly replyBy = computed(() => {
    const day = this.version().replyBy;
    return day === null ? null : formatDate(day);
  });
  protected readonly differencesTitle = computed(() => `Asked differently from ${versionName(this.version().number - 1)}`);
  /** The terms that changed, the items that did, and the ones that are no longer asked for. */
  protected readonly differences = computed<readonly string[]>(() => {
    const version = this.version();
    const left = version.leftOut;
    return [
      ...version.askedDifferently,
      ...version.lines.filter((line) => line.changes.length > 0).map((line) => `Item ${line.number}: ${line.changes.join('; ')}`),
      ...(left.length === 0 ? [] : [`No longer asked for: ${itemWords(left)}`]),
    ];
  });
}
