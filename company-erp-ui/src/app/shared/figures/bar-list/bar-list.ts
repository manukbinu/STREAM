import { NgTemplateOutlet } from '@angular/common';
import { Component, LOCALE_ID, computed, inject, input } from '@angular/core';
import { RouterLink, type Params } from '@angular/router';
import { formatCount } from '../../data/format';
import { ABSOLUTE_LINKS } from '../../navigation/absolute-links';
import { Tooltip } from '../../overlays/tooltip/tooltip';

/** One thing that is counted, and how many of it there are. */
export interface BarListItem {
  /** What is counted: a group, a country. */
  readonly label: string;
  /** What goes before the name and tells two of one name apart: a group's number, a country's code. */
  readonly detail?: string;
  readonly value: number;
  /** A sentence about the row, shown when the pointer rests on it or the keyboard reaches it: its share of the whole, say. It adds to the figure, it never replaces it. */
  readonly description?: string;
  /** Where pressing the row goes: an absolute path of the application, usually the list narrowed to what the row stands for. */
  readonly route?: string;
  readonly queryParams?: Params;
}

interface Row extends BarListItem {
  readonly figure: string;
  /** How long the bar is, as a share of the longest: 0 to 100. */
  readonly share: number;
}

/**
 * How many of each: a ranked list of names, each with its figure and a thin bar as long as the figure is large. It is the form for comparing
 * the parts of something that has many (items by group, suppliers by country), where the slices of a pie could not be told apart.
 *
 * Every bar is one hue: the names are what tell the rows apart, so there is no legend, and the heading of the card that holds the list says
 * what is counted. Each row says its figure in words, so nothing is read from the length or the colour of a bar alone, and the list is a real
 * list for a screen reader (give it a `label`; `unit` is said after each figure: "372 items"). The bars are measured against the largest figure
 * in the list, or against `max` when several lists are to be compared.
 *
 * The screen gives the rows in the order they are to be read (largest first) and as many as are worth reading; what it leaves out goes in
 * `caption`, in words: "and 16 more groups with 131 items". A row with a `route` is a link.
 *
 * ```html
 * <erp-bar-list label="Items by main group" unit="items" [items]="groups()" caption="and 16 more groups with 131 items" />
 * ```
 */
@Component({
  selector: 'erp-bar-list',
  imports: [NgTemplateOutlet, RouterLink, Tooltip],
  templateUrl: './bar-list.html',
  styleUrl: './bar-list.scss',
  providers: [ABSOLUTE_LINKS],
})
export class BarList {
  private readonly locale = inject(LOCALE_ID);

  /** The accessible name of the list: what is counted, and by what. */
  readonly label = input.required<string>();
  readonly items = input.required<readonly BarListItem[]>();
  /** What the figures count, for a screen reader, after each one: "items". */
  readonly unit = input<string | undefined>(undefined);
  /** The figure a full bar stands for. Default: the largest in the list. */
  readonly max = input<number | undefined>(undefined);
  /** What the list leaves out, in words. */
  readonly caption = input<string | undefined>(undefined);

  protected readonly rows = computed<readonly Row[]>(() => {
    const items = this.items();
    const largest = Math.max(this.max() ?? 0, ...items.map((item) => item.value), 0);
    return items.map((item) => ({
      ...item,
      figure: formatCount(item.value, this.locale),
      share: largest > 0 ? Math.min(100, Math.max(0, (item.value / largest) * 100)) : 0,
    }));
  });
}
