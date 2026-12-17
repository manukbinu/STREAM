import { Component, LOCALE_ID, computed, inject, input } from '@angular/core';
import { formatCount } from '../../data/format';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import type { FigureTone } from '../figure-tone';

/** One thing that is counted at every point of the line: the suppliers, day by day. */
export interface TrendSeries {
  readonly label: string;
  readonly tone: Extract<FigureTone, 'primary' | 'accent' | 'secondary'>;
  /** A figure for every point, in the order of the points. */
  readonly values: readonly number[];
}

interface Band {
  readonly label: string;
  readonly tone: TrendSeries['tone'];
  /** The band between this series and the ones under it, and the line along its top. */
  readonly area: string;
  readonly edge: string;
  /** What the series stands at now: its last figure. */
  readonly latest: string;
}

interface Column {
  readonly point: string;
  /** What the pointer is told there: the point, each series' figure and what they add up to. */
  readonly words: string;
  readonly figures: readonly string[];
}

/** The box the lines are drawn in: stretched to the room it is given, so only its proportions mean anything. */
const WIDTH = 100;
const HEIGHT = 40;

/** A round number at or above `value` to end the scale on: 1, 2, 2.5, 5 or 10 times a power of ten. */
export function roundScale(value: number): number {
  if (!(value > 0)) {
    return 1;
  }

  const power = 10 ** Math.floor(Math.log10(value));
  const step = [1, 2, 2.5, 5, 10].find((candidate) => candidate * power >= value) ?? 10;
  return step * power;
}

/**
 * How a few counts moved over time, one on top of the other: the suppliers, the items and the customers of the last fourteen days. Each series is a band
 * of its own hue with a line along its top, the bands stacked so that the top line is what they add up to.
 *
 * It is one scale and one only, from nothing to a round number above the largest total, said at its ends and its middle. The series are named above the
 * drawing with what each stands at now; the pointer is told every figure of the point it rests over; and the whole of it is a table for a screen reader
 * (the drawing is decoration to it), so nothing is read from the picture alone.
 *
 * Give the points in order and a figure of every series for every point; a series with a different number of figures is not drawn. At most three series:
 * the three hues that can be told apart side by side, in the order `primary`, `accent`, `secondary` (never `secondary` on `primary`).
 *
 * ```html
 * <erp-trend-chart label="Records over the last 14 days" [points]="days()" [series]="lists()" totalLabel="All" />
 * ```
 */
@Component({
  selector: 'erp-trend-chart',
  imports: [Tooltip],
  templateUrl: './trend-chart.html',
  styleUrl: './trend-chart.scss',
})
export class TrendChart {
  private readonly locale = inject(LOCALE_ID);

  /** The accessible name of the table: what is counted, and over what time. */
  readonly label = input.required<string>();
  /** What each point is called, in order: a day ("4 Dec"). */
  readonly points = input.required<readonly string[]>();
  /** The series, the one at the bottom of the stack first. */
  readonly series = input.required<readonly TrendSeries[]>();
  /** What the sum of the series is called where it is said: "All". */
  readonly totalLabel = input('Total');

  protected readonly width = WIDTH;
  protected readonly height = HEIGHT;

  /** The series that have a figure for every point: the only ones that can be drawn. */
  private readonly drawable = computed(() => {
    const count = this.points().length;
    return count < 2 ? [] : this.series().filter((series) => series.values.length === count);
  });

  private readonly totals = computed(() => this.points().map((_, index) => this.drawable().reduce((sum, series) => sum + Math.max(0, series.values[index]), 0)));

  /** The round figure the scale ends on. */
  protected readonly top = computed(() => roundScale(Math.max(0, ...this.totals())));
  protected readonly ticks = computed(() => [this.top(), this.top() / 2, 0].map((tick) => this.compact(tick)));

  protected readonly bands = computed<readonly Band[]>(() => {
    const series = this.drawable();
    const count = this.points().length;
    const top = this.top();
    const x = (index: number) => ((index / (count - 1)) * WIDTH).toFixed(2);
    const y = (value: number) => (HEIGHT - (value / top) * HEIGHT).toFixed(2);

    let below = this.points().map(() => 0);
    return series.map((one) => {
      const above = below.map((base, index) => base + Math.max(0, one.values[index]));
      const upper = above.map((value, index) => `${x(index)},${y(value)}`);
      const lower = below.map((value, index) => `${x(index)},${y(value)}`).reverse();
      const band: Band = {
        label: one.label,
        tone: one.tone,
        area: `M${upper.join(' L')} L${lower.join(' L')} Z`,
        edge: `M${upper.join(' L')}`,
        latest: formatCount(one.values[count - 1], this.locale),
      };
      below = above;
      return band;
    });
  });

  protected readonly columns = computed<readonly Column[]>(() => {
    const series = this.drawable();
    const totals = this.totals();
    return this.points().map((point, index) => {
      const figures = series.map((one) => formatCount(one.values[index], this.locale));
      const parts = series.map((one, at) => `${one.label} ${figures[at]}`);
      const sum = series.length > 1 ? [`${this.totalLabel()} ${formatCount(totals[index], this.locale)}`] : [];
      return { point, figures, words: `${point}: ${[...parts, ...sum].join(' · ')}` };
    });
  });

  /** The first, the middle and the last point: what is written under the drawing. */
  protected readonly marks = computed(() => {
    const points = this.points();
    return points.length < 3 ? points : [points[0], points[Math.floor((points.length - 1) / 2)], points[points.length - 1]];
  });

  private compact(value: number): string {
    try {
      return new Intl.NumberFormat(this.locale, { notation: 'compact', maximumFractionDigits: 1 }).format(value);
    } catch {
      return String(value);
    }
  }
}
