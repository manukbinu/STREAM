import { Component, computed, input } from '@angular/core';
import { uniqueId } from '../../overlays/internal/ids';
import type { FigureTone } from '../figure-tone';

/** `bar` is a bar along a track; `ring` is the same measure drawn round a circle, with a short figure in its middle. */
export type MeterShape = 'bar' | 'ring';

/**
 * How much of a whole: "1,184 of 1,331 items name a supplier". A name, the figures in words, and a bar along a track of the same hue: straight (`bar`), or
 * bent into a circle with a short figure in its middle (`ring`, with `emphasis`: "89%"). It is the form for one ratio against its limit, where a pie of
 * two slices would say less.
 *
 * The words are the measure: `figure` is what a person reads and what a screen reader is told (the bar is a `meter` whose value text it is), so
 * nothing is read from the length of the bar alone. The screen writes it, in its own words: the library does not know what is counted.
 *
 * ```html
 * <erp-meter label="Items that name a supplier" [value]="1184" [max]="1331" figure="1,184 of 1,331 (89%)" />
 * <erp-meter shape="ring" emphasis="89%" label="Items that name a supplier" [value]="1184" [max]="1331" figure="1,184 of 1,331" />
 * ```
 */
@Component({
  selector: 'erp-meter',
  template: `
    @if (shape() === 'ring') {
      <div class="dial" role="meter" aria-valuemin="0" [attr.aria-labelledby]="labelId" [attr.aria-valuemax]="limit()" [attr.aria-valuenow]="amount()" [attr.aria-valuetext]="figure()">
        <svg class="drawing" viewBox="0 0 42 42" aria-hidden="true" focusable="false">
          <circle class="groove" cx="21" cy="21" r="15.9155" pathLength="100" />
          @if (amount() > 0) {
            <circle class="sweep" cx="21" cy="21" r="15.9155" pathLength="100" [attr.stroke-dasharray]="percent() + ' ' + (100 - percent())" />
          }
        </svg>
        @if (emphasis(); as short) {
          <span class="emphasis">{{ short }}</span>
        }
      </div>
    }
    <div class="head">
      <span class="label" [id]="labelId">{{ label() }}</span>&ngsp;
      <span class="figure">{{ figure() }}</span>
    </div>
    @if (shape() === 'bar') {
      <div class="track" role="meter" aria-valuemin="0" [attr.aria-labelledby]="labelId" [attr.aria-valuemax]="limit()" [attr.aria-valuenow]="amount()" [attr.aria-valuetext]="figure()">
        @if (amount() > 0) {
          <span class="fill" [style.inline-size.%]="percent()"></span>
        }
      </div>
    }
  `,
  styleUrl: './meter.scss',
  host: { '[attr.data-shape]': 'shape()', '[attr.data-tone]': 'tone()' },
})
export class Meter {
  protected readonly labelId = uniqueId('erp-meter');

  /** What is measured. */
  readonly label = input.required<string>();
  readonly value = input.required<number>();
  /** The whole the value is a part of. */
  readonly max = input.required<number>();
  /** The measure in words: "1,184 of 1,331 (89%)". */
  readonly figure = input.required<string>();
  readonly shape = input<MeterShape>('bar');
  /** The short figure in the middle of a ring: "89%". It only repeats `figure`, which is what is read out. */
  readonly emphasis = input<string | undefined>(undefined);
  /** The hue of the filled part: the figures' own unless two meters side by side are to be told apart. */
  readonly tone = input<Extract<FigureTone, 'primary' | 'accent' | 'secondary'>>('primary');

  /** A whole that is not a positive number is a whole of nothing: the bar is empty, and never wider than its track. */
  protected readonly limit = computed(() => (Number.isFinite(this.max()) && this.max() > 0 ? this.max() : 0));
  protected readonly amount = computed(() => (Number.isFinite(this.value()) ? Math.min(Math.max(this.value(), 0), this.limit()) : 0));
  protected readonly percent = computed(() => (this.limit() > 0 ? (this.amount() / this.limit()) * 100 : 0));
}
