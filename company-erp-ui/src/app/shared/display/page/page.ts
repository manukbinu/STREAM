import { Component, input } from '@angular/core';

/** `default` is for lists and dashboards, `narrow` for a form or a message, `full` has no limit (a wide table, a report). */
export type PageWidth = 'default' | 'narrow' | 'full';

/**
 * The container of a routed screen: the width limit, the padding (which follows the density) and the space between what is in it,
 * so every page lines up with every other. Put a page header first, then the page's content:
 *
 * ```html
 * <erp-page>
 *   <erp-page-header heading="Companies" description="The companies you work for." />
 *   <erp-card> ... </erp-card>
 * </erp-page>
 * ```
 *
 * It is a plain block. The application shell owns `<main>`, so a page adds no landmark of its own.
 */
@Component({
  selector: 'erp-page',
  template: '<ng-content />',
  styleUrl: './page.scss',
  host: { '[attr.data-width]': 'width()' },
})
export class Page {
  readonly width = input<PageWidth>('default');
}
