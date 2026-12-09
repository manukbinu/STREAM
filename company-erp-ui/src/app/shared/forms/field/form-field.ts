import { Component, booleanAttribute, computed, inject, input } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { UI_TEXT } from '../../ui-text';

let nextId = 0;

/**
 * The chrome around a control: a label (with a required mark), the control itself, and one line for a hint or for what is wrong.
 * Every control of the library draws it around its own native element; it is exported for the composite control that a feature
 * builds and wants to look and read the same.
 *
 * - The label is a `<label>`: with a `controlId` it names that element (`for`), without one it names a group (point its
 *   `aria-labelledby` at `labelId`). `labelHidden` keeps it for screen readers only.
 * - The required mark is an asterisk that is hidden from screen readers, followed by the word "required" for them.
 * - The line under the control is reserved (`--erp-field-message-min-height`; `reserve` can give it up), so a message appearing moves nothing. It
 *   shows the `hint` until there are `messages`, and then those, each with an icon and in the danger tone (never colour alone).
 *   The messages sit in a polite live region that is always on the page, so that they are announced when they appear.
 * - A read-only field is just its label and its value: no mark, no line.
 * - A control that has something more to put at the end of the line (a character count) projects it with `erpFieldAside`.
 *
 * The control puts `aria-describedby` on its native element, pointing at `hintId` or `messageId`; both default to ids of the field's own.
 */
@Component({
  selector: 'erp-form-field',
  imports: [Icon],
  templateUrl: './form-field.html',
  styleUrl: './form-field.scss',
})
export class FormField {
  private readonly uid = `erp-field-${nextId++}`;
  protected readonly text = inject(UI_TEXT);

  readonly label = input<string | undefined>(undefined);
  readonly labelId = input<string | undefined>(undefined);
  /** The id of the native element the label is for. Leave it out when the label names a group. */
  readonly controlId = input<string | undefined>(undefined);
  /** Keep the label for screen readers and take it off the screen. */
  readonly labelHidden = input(false, { transform: booleanAttribute });
  readonly required = input(false, { transform: booleanAttribute });
  readonly hint = input<string | undefined>(undefined);
  readonly hintId = input<string | undefined>(undefined);
  /** What is wrong, one sentence each. */
  readonly messages = input<readonly string[]>([]);
  readonly messageId = input<string | undefined>(undefined);
  /** Marks the field as invalid even when there is nothing to say (a group error shown elsewhere). `messages` implies it. */
  readonly invalid = input(false, { transform: booleanAttribute });
  readonly readonly = input(false, { transform: booleanAttribute });
  /**
   * Keeps the line under the control even when there is nothing to say, so that a message appearing moves nothing. A control that is
   * not going to be checked (a checkbox with no rule) can give the room up; the line is there again as soon as it has a hint or a message.
   */
  readonly reserve = input(true, { transform: booleanAttribute });

  protected readonly hintElementId = computed(() => this.hintId() ?? `${this.uid}-hint`);
  protected readonly messageElementId = computed(() => this.messageId() ?? `${this.uid}-messages`);
  protected readonly isInvalid = computed(() => this.invalid() || this.messages().length > 0);
  protected readonly collapsed = computed(() => !this.reserve() && !this.hint() && this.messages().length === 0);
  protected readonly labelVisible = computed(() => !!this.label() && !this.labelHidden());
}
