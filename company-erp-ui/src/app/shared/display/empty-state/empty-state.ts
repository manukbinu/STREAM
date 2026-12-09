import { Component, input } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';

export type EmptyStateSize = 'md' | 'lg';

/**
 * What is shown where there is nothing to show: no company yet, no results, no permission, an area not built. It says what is missing
 * and, when there is one, the way out (the action slot).
 *
 * `md` is for a panel, a table or a card; `lg` is for a whole page. The glyph sits in an inset well, which is how this identity says
 * "nothing is here to read" (docs/adr/0014).
 *
 * ```html
 * <erp-empty-state heading="No branches yet" description="A branch is a place where the company trades.">
 *   <erp-add-button erpEmptyStateActions (action)="add()">Add branch</erp-add-button>
 * </erp-empty-state>
 * ```
 *
 * The heading is a heading of the page's outline: `headingLevel` says which (2, below the page title, unless it is the page's own).
 * Anything else written inside the tag is shown under the sentence and above the actions.
 */
@Component({
  selector: 'erp-empty-state',
  imports: [Icon],
  templateUrl: './empty-state.html',
  styleUrl: './empty-state.scss',
  host: { '[attr.data-size]': 'size()' },
})
export class EmptyState {
  readonly icon = input<IconName>('inbox');
  readonly heading = input.required<string>();
  readonly description = input<string | undefined>(undefined);
  readonly size = input<EmptyStateSize>('md');
  /** The level of the heading in the page's outline. */
  readonly headingLevel = input<1 | 2 | 3 | 4 | 5 | 6>(2);
}
