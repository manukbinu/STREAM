import { Directionality } from '@angular/cdk/bidi';
import { Component, ElementRef, booleanAttribute, computed, inject, input, numberAttribute, viewChild } from '@angular/core';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { afterKey, placesOf, positions, ratio, scaleOf, snap } from './slider-math';

/** A tick for every position of a slider, up to this many: beyond it the marks would run together, and are left out. */
const MAX_TICKS = 50;

/**
 * A number within limits, chosen by dragging a thumb along a track: a native `<input type="range">` in the library's chrome.
 *
 * ```html
 * <erp-slider label="Depth" [min]="0" [max]="2" [step]="1" [labels]="['Subtle', 'Default', 'Strong']" formControlName="depth" />
 * <erp-slider ariaLabel="Opacity" [min]="0" [max]="1" [step]="0.05" unit="%" [valueText]="percent" [(value)]="opacity" />
 * ```
 *
 * It is a form control on `ErpControl`, and holds a number: always on a step (`min`, `max` and `step` are the native field's), never outside the ends. With
 * nothing chosen (`null`) the thumb is at the start and nothing is committed until it is moved.
 *
 *  - **What it says.** The value is read out beside the track (the number and `unit`, or the word for that step when `labels` has one for every step, which
 *    are also shown under the track), and is the `aria-valuetext` of the field, so a screen reader says "Strong", not "2". `valueText` words it as a screen
 *    wants; with `ticks` (or `labels`) a mark stands at every step, up to 50 of them.
 *  - **Keyboard.** The arrows move one step (Right and Up forward, Left and Down back, and in a language read from right to left Left goes forward), Page Up and
 *    Page Down a tenth of the way, Home and End to the ends. They are handled here, not left to the browser, so that they are the same in every browser.
 *  - **Touch.** The thumb is a pointer target of 44 px where the pointer is a finger.
 *  - **Read-only** (or in a modal that shows a record) it is the value in words, flat. A disabled slider leaves the tab order.
 */
@Component({
  selector: 'erp-slider',
  imports: [FormField, FieldValue],
  templateUrl: './slider.html',
  styleUrl: './slider.scss',
})
export class Slider extends ErpControl<number> {
  private readonly direction = inject(Directionality);

  readonly min = input(0, { transform: (value: unknown) => numberAttribute(value, 0) });
  readonly max = input(100, { transform: (value: unknown) => numberAttribute(value, 100) });
  readonly step = input(1, { transform: (value: unknown) => numberAttribute(value, 1) });
  /** A mark at every step, up to 50 (a slider with `labels` has them anyway). */
  readonly ticks = input(false, { transform: booleanAttribute });
  /** A word for each step, in order: shown under the track and said as the value. They count only when there is one for every step. */
  readonly labels = input<readonly string[] | undefined>(undefined);
  /** What follows the number: `%`, ` px`. */
  readonly unit = input('');
  /** The value in the words a screen reader should say (`aria-valuetext`). */
  readonly valueText = input<((value: number) => string) | undefined>(undefined);
  /** Shows the value beside the track. */
  readonly showValue = input(true, { transform: booleanAttribute });

  private readonly native = viewChild<ElementRef<HTMLInputElement>>('field');

  protected readonly scale = computed(() => scaleOf(this.min(), this.max(), this.step()));
  /** Where the thumb is: the value, kept on its steps and within its ends, or the start while there is none. */
  protected readonly current = computed(() => {
    const value = this.value();
    return value === null || !Number.isFinite(value) ? this.scale().min : snap(value, this.scale());
  });
  protected readonly along = computed(() => ratio(this.current(), this.scale()));
  private readonly stepCount = computed(() => positions(this.scale()));
  private readonly index = computed(() => Math.round((this.current() - this.scale().min) / this.scale().step));
  /** The words for the steps, if there is one for each. */
  protected readonly words = computed(() => {
    const labels = this.labels();
    return labels !== undefined && labels.length === this.stepCount() ? labels : null;
  });
  protected readonly marks = computed<readonly number[]>(() => {
    const count = this.stepCount();
    return (this.ticks() || this.words() !== null) && count > 1 && count <= MAX_TICKS ? Array.from({ length: count }, (_, position) => position / (count - 1)) : [];
  });
  /** What the value is called: its word, or the number with its unit. */
  protected readonly readout = computed(() => {
    const words = this.words();
    if (words !== null) {
      return words[this.index()];
    }
    const places = Math.max(placesOf(this.scale().step), placesOf(this.scale().min));
    return `${Number(this.current().toFixed(places))}${this.unit()}`;
  });
  protected readonly spoken = computed(() => this.valueText()?.(this.current()) ?? this.readout());
  protected readonly fieldName = computed(() => {
    const name = this.ngControl?.name;
    return typeof name === 'string' ? name : null;
  });

  /** What the browser's own field did: a drag, or a key it handles itself (the ones this does not are left to it). */
  protected onInput(event: Event): void {
    if (this.isDisabled() || this.isReadonly()) {
      return;
    }

    const next = snap((event.target as HTMLInputElement).valueAsNumber, this.scale());
    if (Number.isFinite(next) && next !== this.value()) {
      this.commit(next);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.altKey || event.ctrlKey || event.metaKey || this.isDisabled() || this.isReadonly()) {
      return;
    }

    const next = afterKey(event.key, this.current(), this.scale(), this.direction.value === 'rtl' ? -1 : 1);
    if (next === null) {
      return;
    }

    // The same in every browser: these keys are not left to the field (a browser's Page Up is not another's).
    event.preventDefault();
    const field = this.native()?.nativeElement;
    if (field !== undefined) {
      field.value = String(next);
    }
    if (next !== this.value()) {
      this.commit(next);
    }
  }

  protected onBlur(): void {
    this.touch();
  }
}
