import { Injectable, computed, signal } from '@angular/core';
import type { ModalSize } from './modal-types';

/** The sizes the content can ask for; `fullscreen` is only ever asked for in the config. */
export type ContentModalSize = Exclude<ModalSize, 'fullscreen'>;

const ORDER: readonly ContentModalSize[] = ['sm', 'md', 'lg', 'xl'];

/**
 * The heaviest form that still fits each size. A plain field weighs 1; a tall control (a text area, an upload, a multi-line
 * lookup) weighs 2. Up to 4 is a compact one-column form, up to 8 a two-column form, up to 16 a larger form with sections, and
 * more than that, or any tab group or line grid, is extra large.
 */
export const MODAL_SIZE_LIMITS = { sm: 4, md: 8, lg: 16 } as const;

export function modalSizeForWeight(weight: number): ContentModalSize {
  if (weight <= MODAL_SIZE_LIMITS.sm) {
    return 'sm';
  }
  if (weight <= MODAL_SIZE_LIMITS.md) {
    return 'md';
  }
  return weight <= MODAL_SIZE_LIMITS.lg ? 'lg' : 'xl';
}

const larger = (a: ContentModalSize, b: ContentModalSize): ContentModalSize => (ORDER.indexOf(a) >= ORDER.indexOf(b) ? a : b);

/**
 * How a modal learns what it holds, so that `size: 'auto'` can pick a size from the content (docs/adr/0015). One instance exists
 * per open modal. Whatever sits inside registers itself: every form field, once the field components exist (Stage 4), with its
 * weight; a tab group or a line grid with `requireAtLeast('xl')`. Plain markup can use the `erpModalWeight` and
 * `erpModalMinSize` directives.
 *
 * The size is decided once, after the content has rendered for the first time, and then it is fixed: a modal that changed size
 * as a field appeared or a validation message showed would be jumping under the person's hands. Content that arrives later
 * than the first render must say so up front, with an explicit size or a minimum.
 */
@Injectable()
export class ModalSizing {
  private nextId = 0;
  private readonly weights = signal<ReadonlyMap<number, number>>(new Map());
  private readonly minimums = signal<ReadonlyMap<number, ContentModalSize>>(new Map());
  private readonly frozen = signal<ContentModalSize | null>(null);

  /** What the content weighs so far. */
  readonly weight = computed(() => [...this.weights().values()].reduce((sum, weight) => sum + weight, 0));

  /** The size the content asks for right now; fixed once `freeze()` has been called. */
  readonly resolved = computed<ContentModalSize>(() => this.frozen() ?? this.measure());

  private readonly measure = computed(() => {
    const fromWeight = modalSizeForWeight(this.weight());
    return [...this.minimums().values()].reduce(larger, fromWeight);
  });

  /** Adds `weight` to what the modal holds. Returns the function that takes it away again (call it when the field goes). */
  register(weight = 1): () => void {
    const id = this.nextId++;
    this.weights.update((current) => new Map(current).set(id, weight));
    return () =>
      this.weights.update((current) => {
        const next = new Map(current);
        next.delete(id);
        return next;
      });
  }

  /** Says the content needs at least `size`, whatever it weighs: for a tab group, a table of lines. */
  requireAtLeast(size: ContentModalSize): () => void {
    const id = this.nextId++;
    this.minimums.update((current) => new Map(current).set(id, size));
    return () =>
      this.minimums.update((current) => {
        const next = new Map(current);
        next.delete(id);
        return next;
      });
  }

  /** Fixes the size at what it is now. The modal does this after the first render. */
  freeze(): void {
    if (this.frozen() === null) {
      this.frozen.set(this.measure());
    }
  }
}
