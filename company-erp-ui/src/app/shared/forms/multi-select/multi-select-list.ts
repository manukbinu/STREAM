import { Component, inject, input, output } from '@angular/core';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import { Spinner } from '../../components/spinner/spinner';
import type { SelectOption } from '../../overlays/select/select';
import { UI_TEXT } from '../../ui-text';

/** The id of the option at `index` in the list of the multi-select with the id `prefix`: the control points at it with `aria-activedescendant`. */
export const multiOptionId = (prefix: string, index: number): string => `${prefix}-option-${index}`;

/** One row of the list: an option, and what the control knows of it. It is also what the keyboard navigation reads (`label`, `disabled`). */
export interface MultiSelectRow<T = unknown> {
  readonly option: SelectOption<T>;
  readonly label: string;
  readonly selected: boolean;
  /** It cannot be changed: the option says so, or the limit has been reached and it is not one of those chosen. */
  readonly disabled: boolean;
}

/** Which of the two buttons at the top of the list can be pressed. */
export interface MultiSelectActions {
  readonly selectAll: boolean;
  readonly clear: boolean;
}

/**
 * What a multi-select shows when it is open, inside the glass panel of the popover: an optional search box, the two buttons that choose
 * everything and nothing, the options with a check box each, and a line that says the list is busy, empty or full. It draws what it is
 * given and reports what happened; the multi-select, which keeps the focus on its control, owns every key and all state. Internal to
 * `erp-multi-select`.
 *
 * The options are not focusable on purpose: the focus stays on the control (or in the search box), which names the active option in
 * `aria-activedescendant`. A press on an option is the pointer's way of doing what Space does there. The two buttons are the one
 * exception: Tab goes into them from the control, and out of them again (see `leave`).
 *
 * For a multi-select that asks the server, the list can also say how many results there are (to a screen reader) and, when the search failed, ends in
 * one more row, "Try again", that the keyboard reaches like the others (arrows and Enter), as the lookup's list does.
 */
@Component({
  selector: 'erp-multi-select-list',
  imports: [Button, Icon, Spinner],
  templateUrl: './multi-select-list.html',
  styleUrl: './multi-select-list.scss',
})
export class MultiSelectList<T = unknown> {
  protected readonly text = inject(UI_TEXT);

  readonly rows = input.required<readonly MultiSelectRow<T>[]>();
  /** The index of the option the keyboard is on, or -1. */
  readonly activeIndex = input(-1);
  /** The multi-select's own id, which the ids of the options are made from. */
  readonly idPrefix = input.required<string>();
  readonly listboxId = input.required<string>();
  /** The name of the list: the id of the label that names it, or the text. */
  readonly labelledBy = input<string | null>(null);
  readonly name = input<string | null>(null);
  readonly searchable = input(false);
  /** What the search box says while it is empty and for a screen reader: the library's "Search" unless the multi-select says otherwise. */
  readonly searchPlaceholder = input<string | null>(null);
  /** What is in the search box. */
  readonly query = input('');
  readonly loading = input(false);
  /** What the list says under its options (busy, empty, no matches, full); nothing when it has nothing to say. */
  readonly status = input('');
  /** What a screen reader is told when the results are there, which is not shown. */
  readonly announcement = input('');
  /** The search failed: the last row offers to try it again. */
  readonly retry = input(false);
  /** The two buttons at the top: `null` leaves them out. */
  readonly actions = input<MultiSelectActions | null>(null);
  /** The list is what the server answered, not everything there is: "Select all" says it chooses what is shown. */
  readonly shownOnly = input(false);

  /** An option was pressed. */
  readonly toggled = output<SelectOption<T>>();
  /** The search box changed. */
  readonly searched = output<string>();
  /** A key went down in the search box. */
  readonly searchKeydown = output<KeyboardEvent>();
  readonly selectedAll = output<void>();
  readonly cleared = output<void>();
  /** "Try again" was pressed. */
  readonly retried = output<void>();
  /** Tab left the buttons, forwards (past the last) or backwards (before the first). The control takes the focus back. */
  readonly left = output<'next' | 'previous'>();

  protected activeId(): string | null {
    return this.activeIndex() >= 0 ? this.optionId(this.activeIndex()) : null;
  }

  protected optionId(index: number): string {
    return multiOptionId(this.idPrefix(), index);
  }

  protected onInput(event: Event): void {
    this.searched.emit((event.target as HTMLInputElement).value);
  }

  /** Tab goes through the two buttons, and past them it leaves the list (the control is told, and takes the focus back). */
  protected onActionsKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Tab' || event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    const buttons = [...(event.currentTarget as HTMLElement).querySelectorAll<HTMLButtonElement>('button:not([disabled])')];
    const edge = event.shiftKey ? buttons[0] : buttons.at(-1);
    if (edge === undefined || event.target !== edge) {
      return;
    }

    if (event.shiftKey) {
      event.preventDefault();
    }
    this.left.emit(event.shiftKey ? 'previous' : 'next');
  }

}
