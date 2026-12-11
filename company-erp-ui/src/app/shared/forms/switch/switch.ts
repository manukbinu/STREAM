import { Component, computed, input } from '@angular/core';
import { ErpControl } from '../control/erp-control';
import { FormField } from '../field/form-field';

/**
 * A toggle for something that is on or off right now (a record's status, a setting): a real native `<input type="checkbox">` with
 * `role="switch"`, drawn by the library as an inset track with a raised knob that slides to the end and fills with the brand colour.
 *
 * ```html
 * <erp-switch label="Status" onText="Active" offText="Inactive" formControlName="isActive" />
 * ```
 *
 * `label` names it, and the name stays the same whichever way it stands. `onText` and `offText` say the state in words beside it, for
 * people who see it (a screen reader is told on or off by the switch itself). Use a checkbox for a choice that waits for a form to be
 * read as a whole ("I agree"), and this for a state.
 */
@Component({
  selector: 'erp-switch',
  imports: [FormField],
  templateUrl: './switch.html',
  styleUrl: './switch.scss',
})
export class Switch extends ErpControl<boolean> {
  /** The state in words while it is on: "Active". */
  readonly onText = input<string | undefined>(undefined);
  /** The state in words while it is off: "Inactive". */
  readonly offText = input<string | undefined>(undefined);

  protected readonly checked = computed(() => this.value() === true);
  protected readonly stateText = computed(() => (this.checked() ? this.onText() : this.offText()));

  protected onToggle(event: Event): void {
    const native = event.target as HTMLInputElement;
    if (this.isReadonly() || this.isDisabled()) {
      native.checked = this.checked();
      return;
    }

    this.commit(native.checked);
  }

  /** A read-only switch shows its state and never changes it: cancelling the click puts it back. */
  protected onClick(event: Event): void {
    if (this.isReadonly()) {
      event.preventDefault();
    }
  }
}
