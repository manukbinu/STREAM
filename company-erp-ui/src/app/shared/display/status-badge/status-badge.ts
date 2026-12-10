import { Component, input } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';

export type StatusTone = 'neutral' | 'success' | 'warning' | 'danger' | 'info';

/**
 * What a badge can be: a status tone, or one of the two colours a person may choose (Settings, Theme), `secondary` and `accent`, for what is not a status but
 * a kind, a category, a label that wants a colour of its own.
 */
export type BadgeTone = StatusTone | 'secondary' | 'accent';

/**
 * A small pill that says where something stands: `Active`, `Closed`, `Overdue`. It is read, not pressed, so it is flat.
 *
 * Colour is never the only signal. The words say it; the dot and the tint only repeat it, and each tone is text in its own hue on its
 * own tint, which the token audit measures. Put the words in `label`, or write them between the tags.
 *
 * A status that has a shape of its own (a period that is open, closed or locked) can give an `icon`, which takes the dot's place: the sign is
 * then a drawing as well as a colour, and the words are still there. The icon is decoration; the words are what a screen reader hears.
 *
 * ```html
 * <erp-status-badge tone="success" label="Active" />
 * <erp-status-badge tone="danger">Overdue</erp-status-badge>
 * <erp-status-badge tone="danger" icon="lock" label="Locked" />
 * ```
 */
@Component({
  selector: 'erp-status-badge',
  imports: [Icon],
  template: `
    @if (icon(); as name) {
      <erp-icon class="icon" [name]="name" size="sm" />
    } @else {
      <span class="dot" aria-hidden="true"></span>
    }
    <span class="label">{{ label() }}<ng-content /></span>
  `,
  styleUrl: './status-badge.scss',
  host: { '[attr.data-tone]': 'tone()' },
})
export class StatusBadge {
  readonly tone = input<BadgeTone>('neutral');
  /** What the badge says. Instead of it, the text written inside the tag is used. */
  readonly label = input<string | undefined>(undefined);
  /** A drawing that goes with the words and takes the place of the dot. */
  readonly icon = input<IconName | undefined>(undefined);
}
