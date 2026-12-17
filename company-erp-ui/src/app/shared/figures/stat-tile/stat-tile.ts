import { NgTemplateOutlet } from '@angular/common';
import { Component, LOCALE_ID, booleanAttribute, computed, inject, input } from '@angular/core';
import { RouterLink, type Params } from '@angular/router';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { Skeleton } from '../../components/skeleton/skeleton';
import { formatCount } from '../../data/format';
import { StatusBadge, type BadgeTone } from '../../display/status-badge/status-badge';
import { ABSOLUTE_LINKS } from '../../navigation/absolute-links';
import type { FigureTone } from '../figure-tone';

/**
 * `raised` is a tile of its own, the neumorphic card; `plain` has no surface of its own, for a row of figures inside a card (a card is never
 * put inside a card).
 */
export type StatTileVariant = 'raised' | 'plain';

/**
 * One figure a page leads with: what it counts, the number, and a line about it. "Customers, 84, 81 active".
 *
 * The number is the chart: a single value is not drawn as a bar. A number is written for the person's language (`1,331`); text is shown as it
 * is given, and nothing yet (`null`) is a dash, or a placeholder while `loading`.
 *
 * With a `route` the whole tile is a link to the list it counts (`queryParams` narrow that list), so it is a real link: it can be opened in a new
 * tab, and a screen reader says "link". A tile that is pressed is raised and sinks when pressed (docs/adr/0014); one that is only read stays as it is.
 *
 * A figure that stands for a status takes a `tone`, and its name is then drawn as the status badge of that tone (a dot and the word, never
 * the colour alone): the stages of a document, side by side.
 *
 * ```html
 * <erp-stat-tile label="Customers" icon="handshake" [value]="84" hint="81 active" route="/operations/customers" />
 * <erp-stat-tile variant="plain" tone="info" label="Waiting for approval" [value]="2" route="/operations/rfqs" [queryParams]="{ status: 'submitted' }" />
 * ```
 */
@Component({
  selector: 'erp-stat-tile',
  imports: [Icon, NgTemplateOutlet, RouterLink, Skeleton, StatusBadge],
  templateUrl: './stat-tile.html',
  styleUrl: './stat-tile.scss',
  providers: [ABSOLUTE_LINKS],
  host: { '[attr.data-variant]': 'variant()' },
})
export class StatTile {
  private readonly locale = inject(LOCALE_ID);

  /** What is counted, in sentence case: "Customers". */
  readonly label = input.required<string>();
  readonly value = input<number | string | null>(null);
  /** A line about the figure: what it is made of, or what it leaves out. */
  readonly hint = input<string | undefined>(undefined);
  readonly icon = input<IconName | undefined>(undefined);
  /**
   * The hue of the well the drawing sits in: the brand's unless a row of tiles is to be told apart at a glance (one hue for each list, the same hue
   * the list has in the charts beside them). The words say what a tile is; the hue only helps the eye find it again.
   */
  readonly iconTone = input<Exclude<FigureTone, 'neutral' | 'muted'>>('primary');
  /**
   * Fills the well with the hue instead of its tint: for the one tile of a row that leads (the work in hand, beside the lists it draws on). A hue a
   * person chose may be any colour, so two tiles are better told apart by a filled well than by a hue of their own.
   */
  readonly iconFilled = input(false, { transform: booleanAttribute });
  /** Draws the name as a status badge of this tone. */
  readonly tone = input<BadgeTone | undefined>(undefined);
  /** Where pressing the tile goes: an absolute path of the application. */
  readonly route = input<string | undefined>(undefined);
  readonly queryParams = input<Params | undefined>(undefined);
  /** The figure is on its way: a placeholder stands in for it until there is one. A figure that is already there stays while it is read again. */
  readonly loading = input(false, { transform: booleanAttribute });
  readonly variant = input<StatTileVariant>('raised');

  protected readonly pending = computed(() => this.loading() && this.value() === null);
  protected readonly figure = computed(() => {
    const value = this.value();
    return value === null ? '–' : typeof value === 'number' ? formatCount(value, this.locale) : value;
  });
}
