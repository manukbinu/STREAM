import { Component, ElementRef, LOCALE_ID, afterRenderEffect, computed, inject, input, output } from '@angular/core';
import { IconButton } from '../../components/button/icon-button';
import { Select, type SelectOption } from '../../overlays/select/select';
import { UI_TEXT } from '../../ui-text';
import { fillText, formatCount, wholeNumber } from '../format';
import { DEFAULT_PAGE_SIZES } from '../list-query';

type Direction = 'first' | 'previous' | 'next' | 'last';

/** What a pressed button hands its focus to when the page it asked for leaves it nothing to press: the way back, or the way on. */
const COUNTERPART: Record<Direction, Direction> = { first: 'next', previous: 'next', next: 'previous', last: 'previous' };

/**
 * The control under a list: which rows are on screen ("1–25 of 132"), the way to the first, previous, next and last page, and how many
 * rows a page holds. It owns nothing: it is told the page, the size and the total, and says what the person asks for; the list changes
 * the address (see `injectListQuery`) and tells it again.
 *
 * ```html
 * <erp-paginator [page]="query.page()" [pageSize]="query.pageSize()" [pageSizes]="query.pageSizes" [total]="total()"
 *                (pageChange)="query.setPage($event)" (pageSizeChange)="query.setPageSize($event)" />
 * ```
 *
 *  - The range is read out politely when it changes, so a person who cannot see the list hears where they are.
 *  - When everything fits one page there is only the count ("5 results"), and with no rows at all, "No results".
 *  - The page-size control is left out in a narrow space (a phone), where the arrows are what is wanted.
 *  - A page beyond the last one is shown as the last; the paginator never asks for a page that does not exist.
 *  - Pressing a button that has just taken the person to the first or the last page leaves it with nothing to press: the focus goes to the
 *    button on the other side, so the keyboard keeps its place.
 */
@Component({
  selector: 'erp-paginator',
  imports: [IconButton, Select],
  templateUrl: './paginator.html',
  styleUrl: './paginator.scss',
})
export class Paginator {
  protected readonly text = inject(UI_TEXT);
  private readonly locale = inject(LOCALE_ID);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The page that is shown, from 1. */
  readonly page = input(1, { transform: wholeNumber(1, 1) });
  /** How many rows a page holds. */
  readonly pageSize = input(DEFAULT_PAGE_SIZES[1], { transform: wholeNumber(DEFAULT_PAGE_SIZES[1], 1) });
  /** How many rows there are in all, on every page. */
  readonly total = input(0, { transform: wholeNumber(0, 0) });
  /** The page sizes a person can choose. The current size is always among them. */
  readonly pageSizes = input<readonly number[]>(DEFAULT_PAGE_SIZES);
  /** The name of the landmark. Default: "Pagination". Two paginators on a page need two names. */
  readonly label = input<string | undefined>(undefined);

  /** The person asked for this page (from 1): the first, previous, next or last. Never the page that is already shown. */
  readonly pageChange = output<number>();
  /** The person chose this many rows per page. */
  readonly pageSizeChange = output<number>();

  protected readonly pageCount = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
  /** The page that is shown: the one asked for, or the last if that is beyond it. */
  protected readonly current = computed(() => Math.min(this.page(), this.pageCount()));
  protected readonly atStart = computed(() => this.current() <= 1);
  protected readonly atEnd = computed(() => this.current() >= this.pageCount());
  protected readonly fitsOnePage = computed(() => this.total() <= this.pageSize());

  protected readonly summary = computed(() => {
    const total = this.total();
    if (total === 0) {
      return this.text.paginatorNoResults;
    }
    if (this.fitsOnePage()) {
      return total === 1 ? this.text.paginatorOneResult : fillText(this.text.paginatorResults, { total: this.number(total) });
    }

    const start = (this.current() - 1) * this.pageSize() + 1;
    const end = Math.min(total, this.current() * this.pageSize());
    return fillText(this.text.paginatorRange, { start: this.number(start), end: this.number(end), total: this.number(total) });
  });

  protected readonly sizeOptions = computed<readonly SelectOption<number>[]>(() => {
    const sizes = new Set([...this.pageSizes(), this.pageSize()]);
    return [...sizes].sort((a, b) => a - b).map((size) => ({ value: size, label: this.number(size) }));
  });

  /** The button the person pressed, until the page it asked for has come. */
  private pressed: Direction | null = null;

  constructor() {
    afterRenderEffect(() => {
      // Read, so that this runs again whenever the person is taken to, or from, an end of the list.
      this.atStart();
      this.atEnd();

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
    const last = this.pageCount();
    const target = direction === 'first' ? 1 : direction === 'previous' ? this.current() - 1 : direction === 'next' ? this.current() + 1 : last;
    const page = Math.min(Math.max(target, 1), last);
    if (page === this.current()) {
      return;
    }

    this.pressed = direction;
    this.pageChange.emit(page);
  }

  protected onSize(size: number | null): void {
    if (size !== null && size !== this.pageSize()) {
      this.pageSizeChange.emit(size);
    }
  }

  private number(value: number): string {
    return formatCount(value, this.locale);
  }

  private button(direction: Direction): HTMLButtonElement | null {
    return this.host.nativeElement.querySelector<HTMLButtonElement>(`[data-page-button="${direction}"] button`);
  }
}
