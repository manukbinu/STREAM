import { Component, input, output } from '@angular/core';

/**
 * The small glass panel of a tooltip. Internal: a feature puts `erpTooltip` on an element. It tells the directive when the pointer is
 * over it, because a tooltip must stay while the pointer moves from the element onto it (WCAG 1.4.13: content on hover is hoverable).
 *
 * The text is also given to assistive technology through the element's `aria-describedby`, so this copy is hidden from it: nobody
 * hears it twice.
 */
@Component({
  selector: 'erp-tooltip-panel',
  template: '{{ text() }}',
  styleUrl: './tooltip-panel.scss',
  host: {
    'aria-hidden': 'true',
    '(pointerenter)': 'hovered.emit(true)',
    '(pointerleave)': 'hovered.emit(false)',
  },
})
export class TooltipPanel {
  readonly text = input.required<string>();
  /** The pointer moved onto the panel (`true`) or off it (`false`). */
  readonly hovered = output<boolean>();
}
