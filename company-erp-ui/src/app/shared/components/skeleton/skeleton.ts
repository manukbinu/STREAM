import { Component, input } from '@angular/core';

export type SkeletonShape = 'line' | 'block' | 'circle';

/**
 * A placeholder shaped like the content that is on its way: a line of text, a block (a card, an image) or a circle (an avatar).
 * Use it instead of a spinner wherever the shape of the result is known, so the page does not jump when the data arrives.
 *
 * It is decoration. Say that something is loading once, on the region that holds the skeletons: `aria-busy="true"` there, and a
 * visible or screen-reader-only "Loading" for the person who cannot see the placeholders.
 *
 * `width` and `height` are any CSS length (`"60%"`, `"12rem"`); a line is one line of text high by default. It sits still for
 * people who ask their system for reduced motion.
 */
@Component({
  selector: 'erp-skeleton',
  template: '',
  styleUrl: './skeleton.scss',
  host: {
    'aria-hidden': 'true',
    '[attr.data-shape]': 'shape()',
    '[style.width]': 'width()',
    '[style.height]': 'height()',
  },
})
export class Skeleton {
  readonly shape = input<SkeletonShape>('line');
  readonly width = input<string | undefined>(undefined);
  readonly height = input<string | undefined>(undefined);
}
