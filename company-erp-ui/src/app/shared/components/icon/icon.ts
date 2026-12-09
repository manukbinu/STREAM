import { Component, computed, input } from '@angular/core';
import { ICONS, type IconName } from './icons';

export type IconSize = 'sm' | 'md' | 'lg' | 'xl';

/**
 * An icon from the library's closed set (see icon-names.json). It takes the colour of the text around it and scales with the
 * `--erp-icon-size-*` tokens. It draws the icon's shapes itself, from plain data (icon-data.ts), so an icon costs a few hundred bytes.
 *
 * Most icons are decoration next to a word and are hidden from screen readers. An icon that stands alone must say what it means:
 * give it a `label`. (Prefer `erp-icon-button` for anything clickable.)
 */
@Component({
  selector: 'erp-icon',
  template: `
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
      @for (shape of shapes(); track $index) {
        @switch (shape[0]) {
          @case ('path') {
            <path [attr.d]="shape[1]['d']" />
          }
          @case ('circle') {
            <circle [attr.cx]="shape[1]['cx']" [attr.cy]="shape[1]['cy']" [attr.r]="shape[1]['r']" />
          }
          @case ('rect') {
            <rect [attr.x]="shape[1]['x']" [attr.y]="shape[1]['y']" [attr.width]="shape[1]['width']" [attr.height]="shape[1]['height']" [attr.rx]="shape[1]['rx']" [attr.ry]="shape[1]['ry']" />
          }
          @case ('line') {
            <line [attr.x1]="shape[1]['x1']" [attr.y1]="shape[1]['y1']" [attr.x2]="shape[1]['x2']" [attr.y2]="shape[1]['y2']" />
          }
          @case ('polyline') {
            <polyline [attr.points]="shape[1]['points']" />
          }
          @case ('polygon') {
            <polygon [attr.points]="shape[1]['points']" />
          }
          @case ('ellipse') {
            <ellipse [attr.cx]="shape[1]['cx']" [attr.cy]="shape[1]['cy']" [attr.rx]="shape[1]['rx']" [attr.ry]="shape[1]['ry']" />
          }
        }
      }
    </svg>
  `,
  styleUrl: './icon.scss',
  host: {
    '[attr.data-size]': 'size()',
    '[attr.role]': 'label() ? "img" : null',
    '[attr.aria-label]': 'label() || null',
    '[attr.aria-hidden]': 'label() ? null : "true"',
  },
})
export class Icon {
  readonly name = input.required<IconName>();
  readonly size = input<IconSize>('md');
  /** The accessible name of an icon that carries meaning on its own. Leave empty for a decorative icon. */
  readonly label = input('');

  protected readonly shapes = computed(() => ICONS[this.name()]);
}
