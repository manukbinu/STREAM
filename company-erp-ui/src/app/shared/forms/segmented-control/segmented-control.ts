import { Component, ElementRef, booleanAttribute, computed, inject, input, viewChildren } from '@angular/core';
import { Directionality } from '@angular/cdk/bidi';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { ErpControl } from '../control/erp-control';
import { radioMove, radioTarget } from '../control/radio-keys';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';

/** One choice of a segmented control or a radio group. */
export interface SegmentedOption<T = unknown> {
  readonly value: T;
  /** What it says; with `iconOnly` it is what a screen reader says, and what appears when the pointer rests on it. */
  readonly label: string;
  readonly icon?: IconName;
  readonly disabled?: boolean;
}

/**
 * One choice among a few (two to five): a pill track with the chosen option raised in it, as a switch between views or modes.
 *
 * ```html
 * <erp-segmented-control label="Colour theme" [options]="modes" [(ngModel)]="mode" />
 * <erp-segmented-control ariaLabel="Colour theme" [iconOnly]="true" size="sm" [options]="modes" formControlName="mode" />
 * ```
 *
 * It is a `radiogroup` of `radio` buttons. One of them is in the tab order (the chosen one, or the first); the arrow keys, in both
 * directions and wrapping, move the focus and choose (the horizontal ones swap in a right-to-left language), Home and End go to
 * the first and last, and Space and Enter choose the focused one. An option can be `disabled`; it is skipped.
 *
 * `label` names the group, and is shown above it unless `showLabel` is false (it is kept for screen readers). Without a label,
 * give an `ariaLabel`. `iconOnly` shows the icons alone, for a toolbar; every option then needs an icon, and its label is its name.
 * `stretch` makes the options share the width they are given. Read-only, it shows the name of the chosen option.
 */
@Component({
  selector: 'erp-segmented-control',
  imports: [FormField, FieldValue, Icon],
  templateUrl: './segmented-control.html',
  styleUrl: './segmented-control.scss',
})
export class SegmentedControl<T = unknown> extends ErpControl<T> {
  private readonly direction = inject(Directionality);

  readonly options = input.required<readonly SegmentedOption<T>[]>();
  /** Shows `label` above the control. It is always there for a screen reader. */
  readonly showLabel = input(true, { transform: booleanAttribute });
  readonly iconOnly = input(false, { transform: booleanAttribute });
  readonly stretch = input(false, { transform: booleanAttribute });

  private readonly buttons = viewChildren<ElementRef<HTMLButtonElement>>('choice');

  /** Which option is the chosen one: -1 for none. */
  protected readonly selectedIndex = computed(() => this.options().findIndex((option) => Object.is(option.value, this.value())));
  protected readonly usable = computed(() => this.options().map((option) => !option.disabled && !this.isDisabled()));
  /** The one option that is in the tab order: the chosen one, or else the first that can be chosen. */
  protected readonly tabStop = computed(() => {
    const selected = this.selectedIndex();
    return selected !== -1 && this.usable()[selected] ? selected : this.usable().indexOf(true);
  });
  protected readonly selectedLabel = computed(() => this.options()[this.selectedIndex()]?.label ?? '');

  protected override focusTarget(): HTMLElement | null {
    return this.buttons()[this.tabStop()]?.nativeElement ?? super.focusTarget();
  }

  protected choose(index: number): void {
    const option = this.options()[index];
    if (option !== undefined && this.usable()[index] && !Object.is(option.value, this.value())) {
      this.commit(option.value);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    const move = radioMove(event.key, this.direction.value === 'rtl');
    const from = this.buttons().findIndex((button) => button.nativeElement === event.target);
    if (move === null || from === -1 || event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    event.preventDefault();
    const target = radioTarget(this.usable(), from, move);
    if (target !== null) {
      this.choose(target);
      this.buttons()[target].nativeElement.focus();
    }
  }

  /** The person has left the whole group, not moved from one option to another. */
  protected onFocusOut(event: FocusEvent): void {
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
      this.touch();
    }
  }
}
