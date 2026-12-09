import { Component, computed, input } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS, type IconName } from './icons';

export type IconSize = 'sm' | 'md' | 'lg' | 'xl';

/**
 * An icon from the library's closed set (see icons.ts). It takes the colour of the text around it and scales with the
 * `--erp-icon-size-*` tokens.
 *
 * Most icons are decoration next to a word and are hidden from screen readers. An icon that stands alone must say what it means:
 * give it a `label`. (Prefer `erp-icon-button` for anything clickable.)
 */
@Component({
  selector: 'erp-icon',
  imports: [LucideDynamicIcon],
  template: '<svg [lucideIcon]="data()" [ariaHidden]="true" focusable="false" />',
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

  protected readonly data = computed(() => ICONS[this.name()]);
}
