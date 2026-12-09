import { Component, computed, inject, input } from '@angular/core';
import { UI_TEXT } from '../../ui-text';

export type SpinnerSize = 'sm' | 'md' | 'lg' | 'xl';
/** `primary` is the brand colour; `muted` is quieter; `inherit` takes the colour of the text around it (inside a button). */
export type SpinnerTone = 'primary' | 'muted' | 'inherit';

/**
 * An indeterminate progress indicator. For people who ask their system for reduced motion it pulses instead of turning.
 *
 * By default it announces itself as "Loading". Where the surrounding text already says so, pass `label=""` to mark it as
 * decoration, so a screen reader does not say it twice.
 */
@Component({
  selector: 'erp-spinner',
  template: `
    <svg viewBox="0 0 50 50" aria-hidden="true" focusable="false">
      <circle class="track" cx="25" cy="25" r="20" />
      <circle class="arc" cx="25" cy="25" r="20" />
    </svg>
  `,
  styleUrl: './spinner.scss',
  host: {
    '[attr.data-size]': 'size()',
    '[attr.data-tone]': 'tone()',
    '[attr.role]': 'accessibleName() ? "progressbar" : null',
    '[attr.aria-label]': 'accessibleName() || null',
    '[attr.aria-hidden]': 'accessibleName() ? null : "true"',
  },
})
export class Spinner {
  private readonly text = inject(UI_TEXT);

  readonly size = input<SpinnerSize>('md');
  readonly tone = input<SpinnerTone>('primary');
  /** What a screen reader says. Defaults to the library's "Loading"; an empty string makes the spinner decorative. */
  readonly label = input<string | undefined>(undefined);

  protected readonly accessibleName = computed(() => this.label() ?? this.text.loading);
}
