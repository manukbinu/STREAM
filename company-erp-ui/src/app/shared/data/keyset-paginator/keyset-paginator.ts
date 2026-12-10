import { Component, ElementRef, LOCALE_ID, afterRenderEffect, booleanAttribute, computed, inject, input, output } from '@angular/core';
import { Button } from '../../components/button/button';
import { IconButton } from '../../components/button/icon-button';
import { Select, type SelectOption } from '../../overlays/select/select';
import { UI_TEXT } from '../../ui-text';
import { formatCount, wholeNumber } from '../format';
import { KEYSET_PAGE_SIZES } from '../keyset-query';

type Direction = 'newest' | 'newer' | 'older';

/** What a pressed button hands its focus to when the page it asked for leaves it nothing to press: the way on, or the way back. */
const COUNTERPART: Record<Direction, Direction> = { newest: 'older', newer: 'older', older: 'newer' };

/**
 * The control under a list that has no pages (a log, read in order from the newest, a page at a time): what is on screen, and the way to the
 * older rows and to the newer ones. Like the paginator it owns nothing: it is told what is shown and whether there is more either way, and says
 * what the person asks for; the list changes the address (see `injectKeysetQuery`) and tells it again.
 *
 * ```html
 * <erp-keyset-paginator summary="50 entries, from 10 Dec 2026, 13:30 back to 9 Dec 2026, 08:12" [hasOlder]="!!page.olderCursor" [hasNewer]="!!page.newerCursor"
 *                       [pageSize]="query.pageSize()" [pageSizes]="query.pageSizes" (older)="..." (newer)="..." (newest)="query.newest()" (pageSizeChange)="query.setPageSize($event)" />
 * ```
 *
 *  - `summary` is the words for where the person is ("50 entries, from … back to …"): it is read out politely when it changes, so a person who cannot
 *    see the list hears where they are. The list writes it, because only it knows what its rows are and what to say of their times.
 *  - **Newer** and **Older** are enabled when there is something in that direction; **Newest** goes back to the first page.
 *  - The page-size control is left out in a narrow space (a phone), where the buttons are what is wanted.
 *  - Pressing a button that has just taken the person to either end leaves it with nothing to press: the focus goes to the button on the other side,
 *    so the keyboard keeps its place.
 */
@Component({
  selector: 'erp-keyset-paginator',
  imports: [Button, IconButton, Select],
  templateUrl: './keyset-paginator.html',
  styleUrl: './keyset-paginator.scss',
})
export class KeysetPaginator {
  protected readonly text = inject(UI_TEXT);
  private readonly locale = inject(LOCALE_ID);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** Where the person is, in words. */
  readonly summary = input('');
  /** There are newer rows than the ones shown. */
  readonly hasNewer = input(false, { transform: booleanAttribute });
  /** There are older rows than the ones shown. */
  readonly hasOlder = input(false, { transform: booleanAttribute });
  /** How many rows a page holds. */
  readonly pageSize = input(KEYSET_PAGE_SIZES[1], { transform: wholeNumber(KEYSET_PAGE_SIZES[1], 1) });
  /** The page sizes a person can choose. The current size is always among them. With only one, there is nothing to choose and no control. */
  readonly pageSizes = input<readonly number[]>(KEYSET_PAGE_SIZES);
  /** The name of the landmark. Default: "Pagination". Two paginators on a page need two names. */
  readonly label = input<string | undefined>(undefined);

  /** The person asked for the older rows. */
  readonly older = output<void>();
  /** The person asked for the newer rows. */
  readonly newer = output<void>();
  /** The person asked for the first page, the newest. */
  readonly newest = output<void>();
  /** The person chose this many rows per page. */
  readonly pageSizeChange = output<number>();

  protected readonly sizeOptions = computed<readonly SelectOption<number>[]>(() => {
    const sizes = new Set([...this.pageSizes(), this.pageSize()]);
    return [...sizes].sort((a, b) => a - b).map((size) => ({ value: size, label: formatCount(size, this.locale) }));
  });
  protected readonly choosable = computed(() => this.sizeOptions().length > 1);

  /** The button the person pressed, until the page it asked for has come. */
  private pressed: Direction | null = null;

  constructor() {
    afterRenderEffect(() => {
      // Read, so that this runs again whenever the person is taken to, or from, an end of the list.
      this.hasNewer();
      this.hasOlder();

      const pressed = this.pressed;
      if (pressed === null) {
        return;
      }
      this.pressed = null;

      // Only if nobody has taken the focus elsewhere in the meantime (the search box, a row): then it is not ours to move.
      const active = this.host.nativeElement.ownerDocument.activeElement;
      const lost = active === null || active === this.host.nativeElement.ownerDocument.body || this.host.nativeElement.contains(active);
      if (lost && this.button(pressed)?.disabled) {
        this.button(COUNTERPART[pressed])?.focus();
      }
    });
  }

  protected go(direction: Direction): void {
    this.pressed = direction;
    (direction === 'newest' ? this.newest : direction === 'newer' ? this.newer : this.older).emit();
  }

  protected onSize(size: number | null): void {
    if (size !== null && size !== this.pageSize()) {
      this.pageSizeChange.emit(size);
    }
  }

  private button(direction: Direction): HTMLButtonElement | null {
    return this.host.nativeElement.querySelector<HTMLButtonElement>(`[data-page-button="${direction}"] button`);
  }
}
