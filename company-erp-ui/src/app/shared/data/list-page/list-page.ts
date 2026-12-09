import { Component, input } from '@angular/core';
import { Page, type PageWidth } from '../../display/page/page';
import { PageHeader } from '../../display/page/page-header';

/**
 * The scaffold of a list screen: the page and its header, the filters, the table on one flat panel, and the paginator under it. It is
 * `erp-page` and `erp-page-header` with the places for the parts of a list, and nothing more: it owns no data, no route and no state.
 *
 * ```html
 * <erp-list-page heading="Companies" description="The companies you work for.">
 *   <erp-add-button erpListActions permission="administration.basic.companies.company.create" (action)="records.create()">Add company</erp-add-button>
 *   <erp-filter-bar erpListFilters ... />
 *   <erp-data-table ... />
 *   <erp-paginator erpListFooter ... />
 * </erp-list-page>
 * ```
 *
 *  - `heading` is the page's one `<h1>`, and `description` the sentence under it.
 *  - `erpListActions` are in the header, at its end: the Add button, which is the view's one filled action, and maybe Export.
 *  - `erpListFilters` is the filter bar, above the panel, on the page.
 *  - What is written without a slot (the table) is on the panel, which is flat: a hairline and no depth.
 *  - `erpListFooter` is the paginator: a strip at the foot of the panel, with a hairline over it. With nothing in it there is no strip.
 *  - `width` is the page's (`default`, `narrow`, `full`).
 *
 * Its spacing comes from tokens and the page's density, so every list in the application is spaced the same.
 */
@Component({
  selector: 'erp-list-page',
  imports: [Page, PageHeader],
  templateUrl: './list-page.html',
  styleUrl: './list-page.scss',
})
export class ListPage {
  /** The page's title. (Not `title`: that is an attribute every element has, and it would give the whole page a tooltip.) */
  readonly heading = input.required<string>();
  readonly description = input<string | undefined>(undefined);
  readonly width = input<PageWidth>('default');
}
