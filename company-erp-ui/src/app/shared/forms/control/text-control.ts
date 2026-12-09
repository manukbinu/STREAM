import { Directive, computed, input, numberAttribute } from '@angular/core';
import { ErpControl } from './erp-control';

/** `maxlength="20"` and `[maxlength]="20"` both arrive as the number 20; anything that is not a number is no limit. */
const toLimit = (value: unknown): number | undefined => {
  const limit = numberAttribute(value, Number.NaN);
  return Number.isNaN(limit) ? undefined : limit;
};

/**
 * What the controls that hold text have in common (the text input, the password input and the text area): the inputs of a native
 * text field, and the handling of what a person types, composition included (a person writing Chinese or Japanese is not
 * interrupted by the value being written back before the composition is over).
 */
@Directive()
export abstract class ErpTextControl extends ErpControl<string> {
  readonly placeholder = input<string | undefined>(undefined);
  readonly maxlength = input<number | undefined, unknown>(undefined, { transform: toLimit });
  /** Passed to the native field: `username`, `current-password`, `new-password`, `email`, `off` ... */
  readonly autocomplete = input<string | undefined>(undefined);

  /** What the native field shows. */
  protected readonly shown = computed(() => this.value() ?? '');
  /** What a read-only control shows in its place. */
  protected readonly readonlyText = computed(() => this.value() ?? '');
  /** The name the form gave the control, which a password manager and a browser use to remember it. */
  protected readonly fieldName = computed(() => {
    const name = this.ngControl?.name;
    return typeof name === 'string' ? name : null;
  });

  private composing = false;

  protected onInput(event: Event): void {
    if (!this.composing && !this.isDisabled()) {
      this.commit((event.target as HTMLInputElement | HTMLTextAreaElement).value);
    }
  }

  protected onCompositionStart(): void {
    this.composing = true;
  }

  protected onCompositionEnd(event: Event): void {
    this.composing = false;
    this.commit((event.target as HTMLInputElement | HTMLTextAreaElement).value);
  }

  protected onBlur(): void {
    this.touch();
  }
}
