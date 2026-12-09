import { Component, ElementRef, booleanAttribute, computed, inject, input, viewChildren } from '@angular/core';
import { Directionality } from '@angular/cdk/bidi';
import { Icon } from '../../components/icon/icon';
import { ErpControl } from '../control/erp-control';
import { radioMove, radioTarget } from '../control/radio-keys';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import type { SegmentedOption } from '../segmented-control/segmented-control';

/** One choice of a radio group: a segmented option, and what only a radio group has room for. */
export interface RadioOption<T = unknown> extends SegmentedOption<T> {
  /** A sentence under the label, in the list. */
  readonly description?: string;
  /** For the swatch variant: any CSS colour (`#2563eb`, `rebeccapurple`, `oklch(...)`). It is data, so it is used only if it is a colour. */
  readonly color?: string;
}

export type RadioGroupVariant = 'list' | 'swatch';

/**
 * A CSS colour that comes from data is put on the page as a custom property, so it must be a colour and nothing else: no `url()`, no
 * second declaration. The browser's own parser is asked where it can be; elsewhere the characters of a colour are the test.
 */
function safeColor(value: string | undefined): string | null {
  if (value === undefined || value.trim() === '') {
    return null;
  }

  if (typeof CSS !== 'undefined' && typeof CSS.supports === 'function') {
    return CSS.supports('color', value) ? value : null;
  }
  return /^[#a-z0-9(),.%\s/+-]+$/i.test(value) && !/url\(|expression/i.test(value) ? value : null;
}

/**
 * One choice among a few, shown in full.
 *
 * - `list` (the default): a vertical list of native radio buttons, each with its label and, if the option has one, a description.
 *   The browser's own radio group behaviour applies: Tab goes to the chosen one, and the arrows move and choose.
 * - `swatch`: round colour swatches, for choosing a colour. The colour of an option is its `color`, painted from a custom property;
 *   the chosen one has a ring and a tick, and every swatch is named by its `label`, so colour is never the only thing there is.
 *   It has the keyboard of a segmented control: one swatch in the tab order, arrows (both axes, wrapping) move and choose.
 *
 * ```html
 * <erp-radio-group label="Notify me" [options]="channels" formControlName="channel" />
 * <erp-radio-group variant="swatch" label="Brand colour" [options]="colours" [(ngModel)]="colour" />
 * ```
 *
 * `label` names the group and is shown above it unless `showLabel` is false. Read-only, it shows the chosen option.
 */
@Component({
  selector: 'erp-radio-group',
  imports: [FormField, FieldValue, Icon],
  templateUrl: './radio-group.html',
  styleUrl: './radio-group.scss',
})
export class RadioGroup<T = unknown> extends ErpControl<T> {
  private readonly direction = inject(Directionality);

  readonly options = input.required<readonly RadioOption<T>[]>();
  readonly variant = input<RadioGroupVariant>('list');
  readonly showLabel = input(true, { transform: booleanAttribute });

  private readonly swatches = viewChildren<ElementRef<HTMLButtonElement>>('swatch');

  protected readonly selectedIndex = computed(() => this.options().findIndex((option) => Object.is(option.value, this.value())));
  protected readonly usable = computed(() => this.options().map((option) => !option.disabled && !this.isDisabled()));
  /** The option the person arrives at with Tab: the chosen one, or the first that can be chosen. */
  protected readonly tabStop = computed(() => {
    const selected = this.selectedIndex();
    return selected !== -1 && this.usable()[selected] ? selected : this.usable().indexOf(true);
  });
  protected readonly selected = computed(() => this.options()[this.selectedIndex()]);

  protected color(option: RadioOption<T>): string | null {
    return safeColor(option.color);
  }

  protected override focusTarget(): HTMLElement | null {
    return this.swatches()[this.tabStop()]?.nativeElement ?? super.focusTarget();
  }

  protected choose(index: number): void {
    const option = this.options()[index];
    if (option !== undefined && this.usable()[index] && !Object.is(option.value, this.value())) {
      this.commit(option.value);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    const move = radioMove(event.key, this.direction.value === 'rtl');
    const from = this.swatches().findIndex((swatch) => swatch.nativeElement === event.target);
    if (move === null || from === -1 || event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    event.preventDefault();
    const target = radioTarget(this.usable(), from, move);
    if (target !== null) {
      this.choose(target);
      this.swatches()[target].nativeElement.focus();
    }
  }

  protected onFocusOut(event: FocusEvent): void {
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
      this.touch();
    }
  }
}
