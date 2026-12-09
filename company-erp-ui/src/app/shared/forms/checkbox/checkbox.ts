import { Component, computed, model } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { ErpControl } from '../control/erp-control';
import { FormField } from '../field/form-field';

/**
 * A checkbox: a real native `<input type="checkbox">`, drawn by the library (an inset well that fills with the brand colour and a
 * tick when it is on), so it keeps the keyboard, the screen reader and the indeterminate state of the platform.
 *
 * ```html
 * <erp-checkbox label="Remember me on this computer" formControlName="rememberMe" />
 * <erp-checkbox hint="Inactive users cannot sign in.">Active</erp-checkbox>
 * ```
 *
 * Its label is the `label` input, or what is put between its tags (or both: the words go in that order). The whole line is
 * the target, so clicking the label toggles it. `indeterminate` shows a dash instead of a tick, for a "some of them"; a person's
 * click clears it (`[(indeterminate)]` to follow it). Read-only, it shows what it holds and cannot be changed; it is not disabled.
 *
 * In a form grid with no label above it, it lines up with the wells of the fields beside it.
 */
@Component({
  selector: 'erp-checkbox',
  imports: [FormField, Icon],
  templateUrl: './checkbox.html',
  styleUrl: './checkbox.scss',
})
export class Checkbox extends ErpControl<boolean> {
  /** Neither on nor off: a group of things some of which are chosen. Cleared by the person's click. */
  readonly indeterminate = model(false);

  protected readonly checked = computed(() => this.value() === true);

  /** The words may be the content between its tags. */
  protected override isNamed(): boolean {
    return super.isNamed() || (this.host.nativeElement.querySelector('.text')?.textContent?.trim() ?? '') !== '';
  }

  protected onToggle(event: Event): void {
    const native = event.target as HTMLInputElement;
    if (this.isReadonly() || this.isDisabled()) {
      native.checked = this.checked();
      return;
    }

    this.indeterminate.set(false);
    this.commit(native.checked);
  }

  /** A read-only checkbox shows its state and never changes it: cancelling the click puts the box back. */
  protected onClick(event: Event): void {
    if (this.isReadonly()) {
      event.preventDefault();
    }
  }
}
