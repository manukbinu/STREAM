import { Component, DestroyRef, ElementRef, afterRenderEffect, booleanAttribute, computed, effect, inject, input, model, output, signal, untracked, viewChild } from '@angular/core';
import { Button } from '../../components/button/button';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import { UI_TEXT } from '../../ui-text';
import { fillText, wholeNumber } from '../format';
import { SEARCH_MAX_LENGTH } from '../list-query';

let nextId = 0;

/**
 * The row above a list: a search box, the filters that belong to the list, and a way to put them all back.
 *
 * ```html
 * <erp-filter-bar searchLabel="Search companies" searchPlaceholder="Search by code or name"
 *                 [search]="query.search()" (searchChange)="query.setSearch($event)"
 *                 [activeCount]="query.activeFilterCount()" (clear)="query.clearFilters()">
 *   <erp-select variant="chip" icon="filter" ariaLabel="Status" [options]="statuses" [value]="query.filters.status()" (valueChange)="query.setFilter('status', $event)" />
 * </erp-filter-bar>
 * ```
 *
 * It is presentational: it does not own the state. The search text comes in as `search` and goes out as `searchChange`, a moment after the
 * person stops typing (`debounce`), at once on Enter and when they leave the box; whatever the list does with it, the box keeps what the
 * person has typed since, and shows what the list says when the list changes it (Clear filters, the Back button). The filters are
 * whatever is written inside the tag, usually `erp-select` and `erp-segmented-control`; they are the list's to keep in step.
 *
 * "Clear filters" is there only while something is active (`activeCount`), with how many things are. Pressing it empties the box and tells
 * the list (`clear`); the focus goes to the search box, because the button is gone.
 *
 * Use controls without a message line in here (`erp-select variant="chip"`, `erp-segmented-control` with `showLabel="false"`), so that the
 * bar is one line. It wraps in a narrow space; the search box then takes the line.
 */
@Component({
  selector: 'erp-filter-bar',
  imports: [Button, Icon, IconButton],
  templateUrl: './filter-bar.html',
  styleUrl: './filter-bar.scss',
})
export class FilterBar {
  protected readonly text = inject(UI_TEXT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly inputId = `erp-filter-search-${nextId++}`;
  protected readonly maxLength = SEARCH_MAX_LENGTH;

  /** The search text, as the list has it. Two-way: `[(search)]`. */
  readonly search = model('');
  /** Whether there is a search box. A list that is filtered only by its controls has none. */
  readonly searchable = input(true, { transform: booleanAttribute });
  /** The name of the search box, which is also what it asks for until something is typed. Default: "Search". */
  readonly searchLabel = input<string | undefined>(undefined);
  /** What the empty box says: "Search by code or name". Default: the label. */
  readonly searchPlaceholder = input<string | undefined>(undefined);
  /** How long after the last key the search is passed on, in milliseconds. */
  readonly debounce = input(300, { transform: wholeNumber(300, 0) });
  /** How many things narrow the list now (the search counts as one). With none, there is nothing to clear. */
  readonly activeCount = input(0, { transform: wholeNumber(0, 0) });
  /** The name of the landmark. Default: "Filters". */
  readonly label = input<string | undefined>(undefined);

  /** The person asked for everything to be put back. The list does it, and tells the bar by changing `search` and `activeCount`. */
  readonly clear = output<void>();

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');

  /** What is in the box, which is ahead of `search` while the person types. */
  protected readonly draft = signal('');
  protected readonly name = computed(() => this.searchLabel() ?? this.text.filterBarSearch);
  protected readonly placeholder = computed(() => this.searchPlaceholder() ?? this.name());
  protected readonly activeText = computed(() => {
    const count = this.activeCount();
    return count === 0 ? '' : count === 1 ? this.text.filterBarActiveOne : fillText(this.text.filterBarActive, { count });
  });

  private timer: ReturnType<typeof setTimeout> | undefined;
  /** What this bar last put into `search`, so that the list handing it back is not taken for a change from outside. */
  private committed: string | null = null;
  /** The person pressed "Clear filters", and the focus has to be found a place when the button goes. */
  private clearing = false;

  constructor() {
    // The box shows what the list says, unless the list is only saying back what the box said a moment ago: the person may have typed
    // on since, and must not have it taken from them.
    effect(() => {
      const incoming = this.search();
      untracked(() => {
        if (incoming !== this.committed) {
          this.committed = null;
          clearTimeout(this.timer);
          this.draft.set(incoming);
        }
      });
    });

    // The button is gone once nothing is active, and a keyboard would be left with nothing: the search box is where it goes.
    afterRenderEffect(() => {
      const count = this.activeCount();
      if (!this.clearing) {
        return;
      }
      this.clearing = false;

      const document = this.host.nativeElement.ownerDocument;
      const lost = document.activeElement === null || document.activeElement === document.body || this.host.nativeElement.contains(document.activeElement);
      if (count === 0 && lost) {
        this.focus();
      }
    });

    this.destroyRef.onDestroy(() => clearTimeout(this.timer));
  }

  /** Puts the focus in the search box. */
  focus(): void {
    this.field()?.nativeElement.focus();
  }

  protected onInput(event: Event): void {
    this.draft.set((event.target as HTMLInputElement).value);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.flush(), this.debounce());
  }

  /** Passes what is in the box on to the list now, if it is not already there. */
  protected flush(): void {
    clearTimeout(this.timer);
    const text = this.draft().trim();
    if (text !== this.search()) {
      this.committed = text;
      this.search.set(text);
    }
  }

  protected clearSearch(): void {
    this.draft.set('');
    this.flush();
    this.focus();
  }

  protected onClear(): void {
    clearTimeout(this.timer);
    this.draft.set('');
    this.committed = null;
    this.clearing = true;
    this.clear.emit();
  }
}
