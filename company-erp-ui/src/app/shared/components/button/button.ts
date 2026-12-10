import { Component, booleanAttribute, computed, inject, input, output } from '@angular/core';
import { PERMISSION_CHECKER, PERMISSION_DENIED_BEHAVIOR, type DeniedBehavior } from '../../permissions/permission';
import { UI_TEXT } from '../../ui-text';
import { Icon, type IconSize } from '../icon/icon';
import type { IconName } from '../icon/icons';
import { Spinner, type SpinnerSize } from '../spinner/spinner';

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'success';
export type ButtonSize = 'sm' | 'md' | 'lg';
export type ButtonType = 'button' | 'submit' | 'reset';

const ICON_SIZE: Record<ButtonSize, IconSize> = { sm: 'sm', md: 'md', lg: 'lg' };
const SPINNER_SIZE: Record<ButtonSize, SpinnerSize> = { sm: 'sm', md: 'sm', lg: 'md' };

let nextHintId = 0;

/**
 * The button every screen uses. Features never write a native `<button>`; lint enforces it.
 *
 * Act on it with `(action)`, which only fires when the button is usable. A button that is disabled, loading or switched off for
 * lack of permission swallows the click, so no handler, ancestor or form can be triggered by it.
 *
 * States:
 *  - `disabled`    unavailable; leaves the tab order.
 *  - `loading`     work is in progress: keeps focus and its width, shows a spinner, and does nothing when pressed again.
 *  - `permission`  a permission code; without it the button is hidden or shown inert (see PERMISSION_DENIED_BEHAVIOR).
 *  - `pressed`     makes it a toggle button; the value is its on/off state.
 *  - `block`       fills the width it is given.
 *  - `truncate`    may be narrower than its text: the label is cut with an ellipsis (a long name in a narrow place, such as a phone).
 *
 * Prefer the named action buttons (`erp-save-button`, `erp-cancel-button`, ...) for the standard actions, and
 * `erp-icon-button` for icon-only buttons.
 */
@Component({
  selector: 'erp-button',
  imports: [Icon, Spinner],
  templateUrl: './button.html',
  styleUrl: './button.scss',
  host: { '[hidden]': 'hidden()', '[attr.data-block]': 'block() ? "" : null', '[attr.data-truncate]': 'truncate() ? "" : null' },
})
export class Button {
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly defaultDeniedBehavior = inject(PERMISSION_DENIED_BEHAVIOR);
  protected readonly text = inject(UI_TEXT);
  protected readonly hintId = `erp-button-hint-${nextHintId++}`;

  readonly variant = input<ButtonVariant>('secondary');
  readonly size = input<ButtonSize>('md');
  readonly type = input<ButtonType>('button');
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly loading = input(false, { transform: booleanAttribute });
  readonly icon = input<IconName | undefined>(undefined);
  readonly iconPosition = input<'start' | 'end'>('start');
  /** Shows only the icon. Then `label` is required (use `erp-icon-button`, which makes sure of it). */
  readonly iconOnly = input(false, { transform: booleanAttribute });
  /** The accessible name when the visible content is not enough: icon-only buttons, or one of many "Edit" buttons in a table. */
  readonly label = input<string | undefined>(undefined);
  /** Fills the width it is given, for the one action of a narrow card such as the sign-in page. */
  readonly block = input(false, { transform: booleanAttribute });
  /** Lets the button be narrower than its text: the label is cut with an ellipsis instead of spilling over the edge. The full text stays in the page for a screen reader. */
  readonly truncate = input(false, { transform: booleanAttribute });
  /** Turns the button into a toggle; the value is whether it is on. */
  readonly pressed = input<boolean | undefined>(undefined);
  /** The permission code the user needs. Without it the button is hidden, or inert if `whenDenied` says so. */
  readonly permission = input<string | undefined>(undefined);
  readonly whenDenied = input<DeniedBehavior | undefined>(undefined);

  /** The button was pressed while it was usable. */
  readonly action = output<MouseEvent>();

  private readonly denied = computed(() => {
    const permission = this.permission();
    return permission !== undefined && !this.checker.can(permission);
  });
  protected readonly hidden = computed(() => this.denied() && (this.whenDenied() ?? this.defaultDeniedBehavior) === 'hide');
  protected readonly blocked = computed(() => this.denied() && !this.hidden());
  private readonly inert = computed(() => this.disabled() || this.loading() || this.blocked());

  protected readonly iconSize = computed(() => ICON_SIZE[this.size()]);
  protected readonly spinnerSize = computed(() => SPINNER_SIZE[this.size()]);

  protected onClick(event: MouseEvent): void {
    if (this.inert()) {
      // Stops the form from submitting and the click from reaching anyone listening above the button.
      event.preventDefault();
      event.stopPropagation();
      return;
    }

    this.action.emit(event);
  }
}
