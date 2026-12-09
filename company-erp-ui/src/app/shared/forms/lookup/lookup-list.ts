import { Component, inject, input, output } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import { Spinner } from '../../components/spinner/spinner';
import { UI_TEXT } from '../../ui-text';
import type { LookupOption } from './lookup';

/** The id of the row at `index` in the list of the lookup with the id `prefix`: the input points at it with `aria-activedescendant`. */
export const lookupOptionId = (prefix: string, index: number): string => `${prefix}-option-${index}`;

/**
 * What a lookup shows when it is open, inside the glass panel of the popover: the results, one row for trying again when the search
 * failed, and a line that says what the list is doing (waiting for more letters, searching, nothing found, failed) and, for a screen
 * reader, how many results there are. It draws what it is given and reports what happened; the lookup, which keeps the focus in its input,
 * owns every key and all state. Internal to `erp-lookup`.
 *
 * The rows are not focusable on purpose: the focus stays in the input, which names the active row in `aria-activedescendant`. "Try again"
 * is a row like the others, so that the keyboard reaches it the way it reaches everything in the list: with the arrows and Enter.
 */
@Component({
  selector: 'erp-lookup-list',
  imports: [Icon, Spinner],
  templateUrl: './lookup-list.html',
  styleUrl: './lookup-list.scss',
})
export class LookupList<T = unknown> {
  protected readonly text = inject(UI_TEXT);

  readonly options = input.required<readonly LookupOption<T>[]>();
  /** Whether an option is the one the lookup holds. Called while the list is drawn, so it may read signals. */
  readonly isSelected = input.required<(option: LookupOption<T>) => boolean>();
  /** The index of the row the keyboard is on, or -1. */
  readonly activeIndex = input(-1);
  /** The lookup's own id, which the ids of the rows are made from. */
  readonly idPrefix = input.required<string>();
  readonly listboxId = input.required<string>();
  readonly name = input<string | null>(null);
  /** The search is under way. */
  readonly loading = input(false);
  /** What the list says under its rows; nothing when it has nothing to say. */
  readonly status = input('');
  /** What a screen reader is told when the results are there, which is not shown. */
  readonly announcement = input('');
  /** The search failed: the last row offers to try it again. */
  readonly retry = input(false);

  /** A result was pressed. */
  readonly picked = output<LookupOption<T>>();
  /** "Try again" was pressed. */
  readonly retried = output<void>();

  protected optionId(index: number): string {
    return lookupOptionId(this.idPrefix(), index);
  }
}
