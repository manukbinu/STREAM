import { Component, input } from '@angular/core';

/**
 * The top of a page: its title, a sentence about it, and what can be done on it.
 *
 *  - `heading` is the page's one `<h1>`; the application shell moves focus to the page when it opens, and the title is what a screen
 *    reader then says;
 *  - `description` is the sentence under it;
 *  - the actions go in the `erpPageActions` slot. They wrap and sit at the end of the line; in a narrow space they take a line of their own.
 *    **A view has one filled (primary) action**; the others are secondary or ghost. This is a rule of the design, not enforced here;
 *  - anything else written inside the tag is shown beside the title: a status badge, a record's code.
 *
 * ```html
 * <erp-page-header heading="Companies" description="The companies you work for.">
 *   <erp-status-badge tone="success" label="Active" />
 *   <erp-add-button erpPageActions (action)="add()">Add company</erp-add-button>
 * </erp-page-header>
 * ```
 */
@Component({
  selector: 'erp-page-header',
  templateUrl: './page-header.html',
  styleUrl: './page-header.scss',
})
export class PageHeader {
  readonly heading = input.required<string>();
  readonly description = input<string | undefined>(undefined);
}
