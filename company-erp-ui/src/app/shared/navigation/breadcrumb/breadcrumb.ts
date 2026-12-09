import { Component, computed, inject, input } from '@angular/core';
import { Router, RouterLink, type UrlTree } from '@angular/router';
import { Icon } from '../../components/icon/icon';
import { UI_TEXT } from '../../ui-text';
import { ABSOLUTE_LINKS } from '../absolute-links';

/** One step of the trail. A step without a `route` is a name only (a module or a section, which has no page of its own). */
export interface BreadcrumbItem {
  readonly label: string;
  readonly route?: string;
}

/** A label longer than this is probably cut off, so it also gets the full text as a tooltip. */
const LONG_LABEL = 28;

interface Crumb {
  readonly label: string;
  readonly url: UrlTree | null;
  readonly current: boolean;
  /** One of the last two: what is left when the room runs out. */
  readonly recent: boolean;
  readonly title: string | null;
}

/**
 * Where the page is in the application: `Administration / Basic / Companies`. The last item is the current page (`aria-current`), and
 * is never a link; the others are links when they have a `route`. Long labels end in an ellipsis, and when the room is narrow only the
 * last two items are shown.
 *
 * It takes the width its parent gives it (it measures itself, not the window), so in a flex row let it grow: `flex: 1; min-width: 0`.
 * Two on one page need two `label`s (a landmark's name has to be unique).
 */
@Component({
  selector: 'erp-breadcrumb',
  imports: [Icon, RouterLink],
  templateUrl: './breadcrumb.html',
  styleUrl: './breadcrumb.scss',
  providers: [ABSOLUTE_LINKS],
})
export class Breadcrumb {
  private readonly router = inject(Router);
  protected readonly text = inject(UI_TEXT);

  readonly items = input.required<readonly BreadcrumbItem[]>();
  /** The accessible name of the landmark. Default: "Breadcrumb". */
  readonly label = input<string | undefined>(undefined);

  protected readonly crumbs = computed<readonly Crumb[]>(() => {
    const items = this.items();
    return items.map((item, index) => {
      const current = index === items.length - 1;
      return {
        label: item.label,
        url: !current && item.route ? this.router.parseUrl(item.route) : null,
        current,
        recent: index >= items.length - 2,
        title: item.label.length > LONG_LABEL ? item.label : null,
      };
    });
  });
}
