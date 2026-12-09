import { Component, input } from '@angular/core';

export type StatusTone = 'neutral' | 'success' | 'warning' | 'danger' | 'info';

/**
 * A small pill that says where something stands: `Active`, `Closed`, `Overdue`. It is read, not pressed, so it is flat.
 *
 * Colour is never the only signal. The words say it; the dot and the tint only repeat it, and each tone is text in its own hue on its
 * own tint, which the token audit measures. Put the words in `label`, or write them between the tags.
 *
 * ```html
 * <erp-status-badge tone="success" label="Active" />
 * <erp-status-badge tone="danger">Overdue</erp-status-badge>
 * ```
 */
@Component({
  selector: 'erp-status-badge',
  template: '<span class="dot" aria-hidden="true"></span><span class="label">{{ label() }}<ng-content /></span>',
  styleUrl: './status-badge.scss',
  host: { '[attr.data-tone]': 'tone()' },
})
export class StatusBadge {
  readonly tone = input<StatusTone>('neutral');
  /** What the badge says. Instead of it, the text written inside the tag is used. */
  readonly label = input<string | undefined>(undefined);
}
