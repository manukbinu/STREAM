import { Component, booleanAttribute, input, output } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { Tooltip } from '../../overlays/tooltip/tooltip';

/**
 * One chip of a multi-select: the words of a chosen option, and, when it can be taken away, the small button that does it. It is read, so
 * it is flat; only the button is pressed. Internal to `erp-multi-select`, which lays the chips out, measures them and knows which are shown.
 *
 * Words longer than the chip's maximum width end in an ellipsis, and a tooltip (given only when they are cut: `cut`) has the whole of
 * them. The button is for the pointer and for screen readers: it is not a stop in the tab order, because the control it belongs to has
 * the keyboard's way of taking a chip away (Backspace, and turning the option off in the list).
 */
@Component({
  selector: 'erp-multi-select-chip',
  imports: [Icon, Tooltip],
  template: `
    <span class="label" [erpTooltip]="label()" [erpTooltipDisabled]="!cut()">{{ label() }}</span>
    @if (removable()) {
      <button
        type="button"
        class="remove"
        tabindex="-1"
        [disabled]="disabled()"
        [attr.aria-label]="removeLabel()"
        (mousedown)="$event.preventDefault()"
        (click)="removed.emit()"
      >
        <erp-icon name="x" size="sm" />
      </button>
    }
  `,
  styleUrl: './multi-select-chip.scss',
  host: {
    '[attr.data-unknown]': 'unknown() ? "" : null',
    '[attr.data-locked]': 'locked() ? "" : null',
    '[attr.data-wrap]': 'wrap() ? "" : null',
  },
})
export class MultiSelectChip {
  readonly label = input.required<string>();
  /** The accessible name of the button, such as "Remove Administrator". */
  readonly removeLabel = input('');
  /** Draws the button that takes the chip away. */
  readonly removable = input(false, { transform: booleanAttribute });
  /** The button is there and cannot be pressed. */
  readonly disabled = input(false, { transform: booleanAttribute });
  /** Its option cannot be changed. */
  readonly locked = input(false, { transform: booleanAttribute });
  /** No option has this value: it is kept and shown as it is, with a dashed edge. */
  readonly unknown = input(false, { transform: booleanAttribute });
  /** The words are cut off, so the tooltip is on. */
  readonly cut = input(false, { transform: booleanAttribute });
  /** The words wrap and the chip is as tall as it needs (a read-only chip), instead of one line that ends in an ellipsis. */
  readonly wrap = input(false, { transform: booleanAttribute });

  /** The button was pressed. */
  readonly removed = output<void>();
}
