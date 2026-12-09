import { Component, inject, input, output } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { Spinner } from '../../components/spinner/spinner';
import { UI_TEXT } from '../../ui-text';
import type { SelectOption, SelectVariant } from './select';

/** The id of the option at `index` in the list of the select with the id `prefix`: the control points at it with `aria-activedescendant`. */
export const optionId = (prefix: string, index: number): string => `${prefix}-option-${index}`;

/**
 * What a select shows when it is open, inside the glass panel of the popover: an optional search box, the options, and a line that says
 * the list is busy or empty. It draws what it is given and reports what happened; the select, which keeps the focus on its control, owns
 * every key and every piece of state. Internal to `erp-select`.
 *
 * The options are not focusable on purpose: the focus stays on the control (or in the search box), which names the active option in
 * `aria-activedescendant`. A press on an option is the pointer's way of doing what Enter does there.
 */
@Component({
  selector: 'erp-select-list',
  imports: [Icon, Spinner],
  templateUrl: './select-list.html',
  styleUrl: './select-list.scss',
})
export class SelectList<T = unknown> {
  protected readonly text = inject(UI_TEXT);

  /** What is drawn: the options that match the search. */
  readonly options = input.required<readonly SelectOption<T>[]>();
  /** Whether an option is the chosen one. Called while the list is drawn, so it may read signals. */
  readonly isSelected = input.required<(option: SelectOption<T>) => boolean>();
  /** The index of the option the keyboard is on, or -1. */
  readonly activeIndex = input(-1);
  /** The select's own id, which the ids of the options are made from. */
  readonly idPrefix = input.required<string>();
  readonly listboxId = input.required<string>();
  /** The name of the list: the id of the label that names it, or the text. */
  readonly labelledBy = input<string | null>(null);
  readonly name = input<string | null>(null);
  readonly variant = input<SelectVariant>('field');
  readonly searchable = input(false);
  /** What is in the search box. */
  readonly query = input('');
  readonly loading = input(false);
  /** What the list says under its options (busy, empty, no matches); nothing when it has nothing to say. */
  readonly status = input('');

  /** An option was pressed. */
  readonly picked = output<SelectOption<T>>();
  /** The search box changed. */
  readonly searched = output<string>();
  /** A key went down in the search box. */
  readonly searchKeydown = output<KeyboardEvent>();

  protected activeId(): string | null {
    return this.activeIndex() >= 0 ? this.optionId(this.activeIndex()) : null;
  }

  protected optionId(index: number): string {
    return optionId(this.idPrefix(), index);
  }

  protected onInput(event: Event): void {
    this.searched.emit((event.target as HTMLInputElement).value);
  }
}
