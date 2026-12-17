import { NgTemplateOutlet } from '@angular/common';
import { Component, LOCALE_ID, booleanAttribute, computed, inject, input } from '@angular/core';
import { RouterLink, type Params } from '@angular/router';
import { formatCount } from '../../data/format';
import { ABSOLUTE_LINKS } from '../../navigation/absolute-links';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import { sharePercent, type FigureTone } from '../figure-tone';

/** One part of the whole a ring is drawn of. */
export interface DonutSegment {
  readonly label: string;
  readonly value: number;
  readonly tone: FigureTone;
  /** A sentence about the part, shown when the pointer rests on its row or the keyboard reaches it. It adds to the figure, it never replaces it. */
  readonly description?: string;
  /** Where pressing its row goes: an absolute path of the application, usually the list narrowed to what the part stands for. */
  readonly route?: string;
  readonly queryParams?: Params;
}

export type DonutSize = 'md' | 'lg';

interface Arc {
  readonly tone: FigureTone;
  /** `stroke-dasharray` and `stroke-dashoffset`, in hundredths of the way round. */
  readonly dash: string;
  readonly offset: number;
}

interface Entry extends DonutSegment {
  readonly figure: string;
  readonly share: string;
}

/** The room between two parts, in hundredths of the way round: the surface showing through, never a line drawn round a part. */
const GAP = 1.2;

/**
 * One whole and its few parts, at a glance: a ring cut into the parts, the whole in the middle, and beside it every part by name with its figure and its
 * share. It is for a handful of parts (six at most; fold the rest into one "Other"): where there are many, or they must be compared closely, a bar list
 * says more.
 *
 * The list beside the ring is the chart for a screen reader and for anyone who does not tell the colours apart: a real list, named by `label`, each part
 * in words (`unit` is said after each figure). The ring itself is decoration to it. A part with a `route` is a link. The parts are drawn in the order
 * they are given, from the top, clockwise, with the surface showing between them. When `total` is more than the parts add up to, the rest of the ring is
 * left empty.
 *
 * ```html
 * <erp-donut-chart label="Suppliers by category" unit="suppliers" figure="8,063" caption="suppliers" [segments]="categories()" />
 * ```
 */
@Component({
  selector: 'erp-donut-chart',
  imports: [NgTemplateOutlet, RouterLink, Tooltip],
  templateUrl: './donut-chart.html',
  styleUrl: './donut-chart.scss',
  providers: [ABSOLUTE_LINKS],
  host: { '[attr.data-size]': 'size()', '[attr.data-stacked]': 'stacked() ? "" : null' },
})
export class DonutChart {
  private readonly locale = inject(LOCALE_ID);

  /** The accessible name of the list of parts: what the whole is, and what it is split by. */
  readonly label = input.required<string>();
  readonly segments = input.required<readonly DonutSegment[]>();
  /** What stands in the middle of the ring: the whole, as it is read ("8,063"). */
  readonly figure = input<string | undefined>(undefined);
  /** The word under it: what the whole counts ("suppliers"). */
  readonly caption = input<string | undefined>(undefined);
  /** What the figures count, for a screen reader, after each one. */
  readonly unit = input<string | undefined>(undefined);
  /** The whole the ring stands for. Default: what the parts add up to. */
  readonly total = input<number | undefined>(undefined);
  readonly size = input<DonutSize>('md');
  /** Puts the list under the ring instead of beside it: for a narrow card. */
  readonly stacked = input(false, { transform: booleanAttribute });

  private readonly whole = computed(() => {
    const sum = this.segments().reduce((all, segment) => all + Math.max(0, segment.value), 0);
    return Math.max(this.total() ?? 0, sum);
  });

  protected readonly arcs = computed<readonly Arc[]>(() => {
    const whole = this.whole();
    const parts = this.segments().filter((segment) => segment.value > 0);
    if (whole <= 0) {
      return [];
    }

    // One part that is the whole is a closed ring; otherwise each part gives up a little room at its end.
    const alone = parts.length === 1 && parts[0].value >= whole;
    let start = 0;
    return parts.map((segment) => {
      const length = (segment.value / whole) * 100;
      const drawn = alone ? 100 : Math.max(length - GAP, 0.4);
      const arc: Arc = { tone: segment.tone, dash: `${drawn} ${100 - drawn}`, offset: -(start + (alone ? 0 : (length - drawn) / 2)) };
      start += length;
      return arc;
    });
  });

  protected readonly entries = computed<readonly Entry[]>(() => {
    const whole = this.whole();
    return this.segments().map((segment) => ({ ...segment, figure: formatCount(segment.value, this.locale), share: sharePercent(segment.value, whole) }));
  });
}
