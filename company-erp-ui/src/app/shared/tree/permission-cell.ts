import { Component, computed, inject, input, output } from '@angular/core';
import { Icon } from '../components/icon/icon';
import type { IconName } from '../components/icon/icons';
import { UI_TEXT } from '../ui-text';

/**
 * What a cell of the permission matrix holds (internal to it): a box to tick (the native checkbox, drawn by the library as `erp-checkbox`
 * is), a mark and a word for the effective view, or nothing where the action is not on the row. It keeps the look of each state in one
 * place, and tells the matrix when the person ticks or unticks a box; where the keyboard is and what the ticks mean are the matrix's.
 *
 * A box that something above covers, or that nothing may change, takes the press and does nothing with it: the box keeps its answer and
 * stays in the Tab order, so that a screen reader can still read why.
 */
@Component({
  selector: 'erp-permission-cell',
  imports: [Icon],
  templateUrl: './permission-cell.html',
  styleUrl: './permission-cell.scss',
  host: { '[attr.data-readonly]': 'editable() ? null : ""' },
})
export class PermissionCell {
  protected readonly text = inject(UI_TEXT);

  readonly kind = input.required<'box' | 'mark' | 'empty'>();
  /** `off`, `granted` or `covered` for a box; for a mark, where the answer comes from. */
  readonly state = input('off');
  /** The box is ticked, here or from above. */
  readonly on = input(false);
  /** Something above ticks it: it cannot be unticked here. */
  readonly covered = input(false);
  /** The matrix can be changed at all. */
  readonly editable = input(false);
  /** The accessible name of a box, or the sentence a screen reader reads in place of a mark. */
  readonly label = input('');
  /** What the pointer is told. */
  readonly title = input<string | null>(null);
  readonly icon = input<IconName | null>(null);
  readonly word = input('');
  /** 0 for the box the keyboard is on, -1 for the others. */
  readonly stop = input<0 | -1>(-1);

  /** The person ticked (`true`) or unticked (`false`) a box that can be changed. */
  readonly toggled = output<boolean>();

  protected readonly readOnly = computed(() => (!this.editable() && !this.covered() ? 'true' : null));

  /** A press on a box that cannot be changed is cancelled, so the browser does not flip it. */
  protected onClick(event: Event): void {
    if (!this.editable() || this.covered()) {
      event.preventDefault();
    }
  }

  protected onChange(event: Event): void {
    const box = event.target as HTMLInputElement;
    if (!this.editable() || this.covered()) {
      box.checked = this.on();
      return;
    }
    this.toggled.emit(box.checked);
  }
}
