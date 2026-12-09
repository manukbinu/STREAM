import { Component, computed, input } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { ErpTextControl } from '../control/text-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';

export type TextInputType = 'text' | 'email' | 'search' | 'tel' | 'url';
export type TextInputMode = 'none' | 'text' | 'tel' | 'url' | 'email' | 'numeric' | 'decimal' | 'search';

/** The kinds of text that are not words, so that a keyboard must not capitalise them and a spell checker must not underline them. */
const NOT_PROSE: ReadonlySet<string> = new Set(['email', 'url', 'tel']);

/**
 * A single line of text: an inset well with the native `<input>` in it (docs/adr/0014: inset means "type here").
 *
 * ```html
 * <erp-text-input label="Email" type="email" autocomplete="username" formControlName="email" />
 * ```
 *
 * It is a form control on `ErpControl`: it works with `formControlName` and `[formControl]`, shows what is wrong with its value
 * once the person has left it or the form is submitted, and is a flat label-and-value when read-only (or in a modal that shows a
 * record). `icon` puts an icon at the start of the well; `autocomplete`, `inputmode` and `maxlength` go to the native field.
 */
@Component({
  selector: 'erp-text-input',
  imports: [FormField, FieldValue, Icon],
  templateUrl: './text-input.html',
  styleUrl: './text-input.scss',
})
export class TextInput extends ErpTextControl {
  readonly type = input<TextInputType>('text');
  readonly inputmode = input<TextInputMode | undefined>(undefined);
  /** An icon at the start of the well, such as `search`. It is decoration: the label names the field. */
  readonly icon = input<IconName | undefined>(undefined);

  /** Email addresses, addresses of pages, telephone numbers and user names are not prose. */
  protected readonly literal = computed(() => NOT_PROSE.has(this.type()) || this.autocomplete() === 'username');
}
