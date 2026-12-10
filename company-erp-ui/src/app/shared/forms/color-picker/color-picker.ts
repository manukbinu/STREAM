import { Component, DestroyRef, ElementRef, booleanAttribute, computed, inject, input, numberAttribute, signal, untracked, viewChild } from '@angular/core';
import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import { fillText } from '../../data/format';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { RadioGroup, type RadioOption } from '../radio-group/radio-group';
import { VALIDATION_MESSAGES, describeErrors } from '../validation/validation-messages';
import { completeHex, contrastBetween, floorTo, normalizeHex, shortHex } from './color-math';
import { COLOR_PRESETS, type ColorPreset } from './color-presets';

/** A colour from a template: anything that is not one is no colour (`against="white"` is not a promise the picker can keep). */
const asColour = (value: unknown): string | null => normalizeHex(value);

/**
 * A colour, as `#rrggbb`: a swatch that opens the browser's own colour chooser, a field for the hex code, a row of preset colours, and how well the colour
 * reads against another one.
 *
 * ```html
 * <erp-color-picker label="Text colour" against="#ffffff" againstLabel="the page" formControlName="text" />
 * <erp-color-picker ariaLabel="Brand colour" clearable fallback="#2563eb" placeholder="Built-in colour" [(value)]="brand" />
 * ```
 *
 * It is a form control on `ErpControl`, like the others, and what it holds is **`#rrggbb` in lower case, or `null`** (nothing chosen: the built-in colour).
 * A colour that is not complete never leaves the control: what is typed stays in the field until it is six hex digits (`#2563eb`, in either case, with or
 * without the `#`), and only then is it the value. A short code (`#25f`) is written out when the person leaves the field or presses Enter, and Escape puts
 * back what was there. While the field holds something that is not a colour, the control is invalid (the error `color`, worded by the validation message
 * registry, shown once the person has left it or the form is saved), so Save is refused: the form never keeps what the field no longer shows.
 *
 *  - **The browser's own chooser** is a native `<input type="color">` laid over the swatch: for a fine choice, with the eyedropper where the browser has one.
 *  - **Presets** (`presets`, 12 clear hues by default; `[]` for none) are round swatches with the keyboard of a radio group, each named by its colour.
 *  - **Contrast.** With `against` (a colour, `#rrggbb`) it says how the chosen colour reads on it, in words and with a drawing: "4.8:1 passes AA" or
 *    "2.1:1 fails AA" (`minContrast` is 4.5: the AA minimum for text; use 3 for a boundary or a fill). The ratio is cut, never rounded up, and with
 *    `againstLabel` the sentence names what it is measured against. It does not stop the choice: whether a colour may be used is the screen's, and the
 *    theme engine's contrast guard.
 *  - **Empty.** `clearable` puts a button in the field that goes back to nothing; `fallback` is the colour the swatch and the contrast show while there is
 *    none, and `placeholder` is what the empty field says.
 *  - **Read-only, disabled.** Read-only is the colour and its code, flat. A disabled picker leaves the tab order.
 */
@Component({
  selector: 'erp-color-picker',
  imports: [FormField, FieldValue, Icon, IconButton, RadioGroup],
  templateUrl: './color-picker.html',
  styleUrl: './color-picker.scss',
})
export class ColorPicker extends ErpControl<string> {
  private readonly validationMessages = inject(VALIDATION_MESSAGES);

  /** The colour this one is measured against, as `#rrggbb`: the page it is to be read on. */
  readonly against = input<string | null, unknown>(null, { transform: asColour });
  /** What the colour is measured against, for the sentence: "4.8:1 against the page passes AA". */
  readonly againstLabel = input<string | undefined>(undefined);
  /** The contrast that passes: 4.5 for text, 3 for a boundary or a fill. */
  readonly minContrast = input(4.5, { transform: (value: unknown) => numberAttribute(value, 4.5) });
  /** The colours to choose from at a glance. */
  readonly presets = input<readonly ColorPreset[]>(COLOR_PRESETS);
  /** The person may leave it empty: a button puts it back to nothing. */
  readonly clearable = input(false, { transform: booleanAttribute });
  /** The colour shown, and measured, while there is none. */
  readonly fallback = input<string | null, unknown>(null, { transform: asColour });
  /** What the field says while it is empty. */
  readonly placeholder = input<string | undefined>(undefined);

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  /** What is in the hex field when it is not the value: something half typed. `null` follows the value. */
  private readonly draft = signal<string | null>(null);
  /** The person has been in the hex field and left it: for a control with no form to say it is touched. */
  private readonly left = signal(false);
  /** The form control this one has put its check on. */
  private attached: AbstractControl | null = null;

  protected readonly name = computed(() => this.label() ?? this.ariaLabel() ?? this.text.colorPickerName);
  /** The names of the parts, which say whose colour it is: a page with five pickers has five swatches. */
  protected readonly swatchName = computed(() => fillText(this.text.colorPickerSwatch, { name: this.name() }));
  protected readonly hexName = computed(() => fillText(this.text.colorPickerHex, { name: this.name() }));
  protected readonly presetsName = computed(() => fillText(this.text.colorPickerPresets, { name: this.name() }));
  /** What the hex field shows. */
  protected readonly shown = computed(() => this.draft() ?? this.value() ?? '');
  /** The colour of the swatch: the value, or the one shown instead while there is none. */
  protected readonly color = computed(() => normalizeHex(this.value()) ?? this.fallback());
  /** What the native chooser starts from: it needs a colour, whatever is shown. */
  protected readonly chooserValue = computed(() => this.color() ?? '#000000');
  /** The field holds something that is not a colour (and it is not empty where empty is allowed). */
  protected readonly unreadable = computed(() => {
    const draft = this.draft();
    return draft !== null && completeHex(draft) === null && !(draft.trim() === '' && this.clearable());
  });
  protected readonly canClear = computed(() => this.clearable() && !this.isDisabled() && (this.value() !== null || this.draft() !== null));

  /** The words under the control: what the form says is wrong once the person has been there, or, with no form, what is wrong with the field. */
  protected readonly messages = computed<readonly string[]>(() => {
    if (this.isReadonly()) {
      return [];
    }
    if (this.ngControl !== null) {
      return this.errorMessages();
    }
    return this.unreadable() && this.left() ? describeErrors({ color: true }, this.validationMessages, { label: this.label() ?? this.ariaLabel() }) : [];
  });
  protected readonly invalidState = computed(() => this.messages().length > 0);

  protected readonly swatches = computed<readonly RadioOption<string>[]>(() =>
    this.presets().flatMap((preset) => {
      const value = normalizeHex(preset.value);
      return value === null ? [] : [{ value, label: preset.name, color: value }];
    }),
  );

  /** How the colour reads against `against`, in words, or nothing when there is nothing to measure. */
  protected readonly readout = computed(() => {
    const against = this.against();
    const color = this.color();
    const ratio = against === null || color === null ? null : contrastBetween(color, against);
    if (ratio === null) {
      return null;
    }

    const passes = ratio >= this.minContrast();
    const named = this.againstLabel();
    const template = named ? (passes ? this.text.colorPickerPassesAgainst : this.text.colorPickerFailsAgainst) : passes ? this.text.colorPickerPasses : this.text.colorPickerFails;
    return { passes, text: fillText(template, { ratio: floorTo(ratio, 1).toFixed(1), name: named ?? '' }) };
  });

  protected readonly readonlyText = computed(() => this.value() ?? '');
  protected readonly fieldName = computed(() => {
    const name = this.ngControl?.name;
    return typeof name === 'string' ? name : null;
  });

  /** What this control asks of the form control it is bound to: that the field holds a colour. */
  private readonly check: ValidatorFn = (): ValidationErrors | null => (this.unreadable() ? { color: true } : null);

  constructor() {
    super();
    inject(DestroyRef).onDestroy(() => {
      if (this.attached !== null) {
        this.attached.removeValidators(this.check);
        this.attached.updateValueAndValidity({ emitEvent: false });
      }
    });
  }

  /** Puts the check on the form control the first time it is there (the form directive wires it after the constructor), and again if it is another one. */
  override ngAfterContentChecked(): void {
    super.ngAfterContentChecked();

    const control = this.ngControl?.control ?? null;
    if (control !== this.attached) {
      this.attached?.removeValidators(this.check);
      this.attached = control;
      control?.addValidators(this.check);
      control?.updateValueAndValidity();
    }
  }

  /** The form sets the value: it wins over anything half-typed, which is what `reset()` is for. */
  override writeValue(value: string | null): void {
    this.draft.set(null);
    this.left.set(false);
    super.writeValue(normalizeHex(value));
  }

  protected onTyping(event: Event): void {
    if (this.isDisabled() || this.isReadonly()) {
      return;
    }

    const text = (event.target as HTMLInputElement).value;
    const complete = completeHex(text);
    if (complete !== null) {
      this.take(complete);
    } else if (text.trim() === '' && this.clearable()) {
      this.take(null);
    } else {
      const was = this.unreadable();
      this.draft.set(text);
      this.revalidate(was);
    }
  }

  protected onBlur(): void {
    // A short code is written out when the person is done with it.
    this.expand();
    this.left.set(true);
    this.touch();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter') {
      this.expand();
    } else if (event.key === 'Escape' && this.draft() !== null) {
      // Puts back what was there; nothing else hears it (a modal below would ask to discard the form).
      event.stopPropagation();
      const was = this.unreadable();
      this.draft.set(null);
      this.revalidate(was);
    }
  }

  /** The browser's own chooser: it only ever gives a whole colour. */
  protected onChosen(event: Event): void {
    if (!this.isDisabled() && !this.isReadonly()) {
      this.take(completeHex((event.target as HTMLInputElement).value));
    }
  }

  protected onPreset(value: string | null): void {
    if (!this.isDisabled() && !this.isReadonly()) {
      this.take(value);
    }
  }

  protected clear(): void {
    this.take(null);
    this.field()?.nativeElement.focus();
  }

  /** The value is this colour; whatever was half typed is no more. */
  private take(color: string | null): void {
    const was = this.unreadable();
    this.draft.set(null);
    if (color !== this.value()) {
      this.commit(color);
    }
    this.revalidate(was);
  }

  private expand(): void {
    const draft = this.draft();
    const written = draft === null ? null : shortHex(draft);
    if (written !== null) {
      this.take(written);
    }
  }

  /** The form control is asked again whether the field holds a colour, when that has changed (a value that is committed asks it itself). */
  private revalidate(was: boolean): void {
    if (was !== this.unreadable()) {
      untracked(() => this.attached?.updateValueAndValidity());
    }
  }
}
