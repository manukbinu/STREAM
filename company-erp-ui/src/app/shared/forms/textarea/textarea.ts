import { Component, booleanAttribute, computed, inject, input, numberAttribute } from '@angular/core';
import { ErpTextControl } from '../control/text-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { UI_TEXT } from '../../ui-text';

/**
 * Several lines of text. It is the text input's well with a native `<textarea>` in it, which the person can make taller (and only
 * taller or shorter: it does not resize sideways). It weighs 2 when a modal works out its size, because it is a tall control.
 *
 * ```html
 * <erp-textarea label="Notes" [rows]="4" maxlength="500" counter formControlName="notes" />
 * ```
 *
 * `rows` is how tall it starts. With a `maxlength`, `counter` shows "12 / 200" at the end of the line under it (a screen reader
 * hears "12 of 200 characters" when it reads the field, not at every key). Enter makes a new line; it does not submit the form.
 */
@Component({
  selector: 'erp-textarea',
  imports: [FormField, FieldValue],
  templateUrl: './textarea.html',
  styleUrl: './textarea.scss',
})
export class Textarea extends ErpTextControl {
  private readonly words = inject(UI_TEXT);

  readonly rows = input(3, { transform: (value: unknown) => numberAttribute(value, 3) });
  /** Shows how much of the limit is used. It needs a `maxlength`. */
  readonly counter = input(false, { transform: booleanAttribute });

  protected override readonly modalWeight = 2;

  protected readonly counterId = `${this.id}-counter`;
  protected readonly counting = computed(() => this.counter() && this.maxlength() !== undefined);
  private readonly length = computed(() => (this.value() ?? '').length);
  protected readonly counterText = computed(() => `${this.length()} / ${this.maxlength()}`);
  protected readonly counterName = computed(() => `${this.length()} of ${this.maxlength()} ${this.words.characters}`);
  /** The hint or the messages, and the count. */
  protected readonly describedByAll = computed(() => [this.describedBy(), this.counting() ? this.counterId : null].filter(Boolean).join(' ') || null);
}
