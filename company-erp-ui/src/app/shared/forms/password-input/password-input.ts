import { Component, computed, signal } from '@angular/core';
import { IconButton } from '../../components/button/icon-button';
import { ErpTextControl } from '../control/text-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';

/** What a read-only password field shows: that there is one, and never how long it is or what it says. */
const MASK = '•'.repeat(8);

/**
 * A password: the text input with its text hidden, and a button inside the well that shows it for as long as the person wants.
 *
 * ```html
 * <erp-password-input label="Password" autocomplete="current-password" formControlName="password" />
 * <erp-password-input label="New password" autocomplete="new-password" hint="Choose a long one." formControlName="newPassword" />
 * ```
 *
 * `autocomplete` is `current-password` unless it says `new-password` (a field where the person chooses one), which is what lets a
 * password manager fill it or suggest one. The toggle changes its own name between "Show password" and "Hide password", so a
 * screen reader hears the action; pressing it with the mouse keeps the cursor in the field, and it never loses what was typed.
 * The value is not logged or exposed anywhere, and a read-only password field only says that there is one.
 */
@Component({
  selector: 'erp-password-input',
  imports: [FormField, FieldValue, IconButton],
  templateUrl: './password-input.html',
  styleUrl: './password-input.scss',
})
export class PasswordInput extends ErpTextControl {
  protected readonly revealed = signal(false);

  protected override readonly readonlyText = computed(() => ((this.value() ?? '') === '' ? '' : MASK));

  protected toggle(): void {
    this.revealed.update((revealed) => !revealed);
  }
}
