import { Component, input } from '@angular/core';

/**
 * A surface that groups related content. Its look (border, radius, shadow, padding) comes from the `--erp-card-*` tokens, so the
 * Layout menu can change every card in the application at once.
 *
 * Two variants (docs/adr/0014): `raised`, the neumorphic card, for widgets and groups of controls; and `flat`, a plain bordered
 * surface with no depth, for panels that hold dense data such as a table, or a card inside another card.
 *
 * Slots, besides the content itself:
 *  - `erpCardActions`  buttons at the end of the header (needs a `heading`);
 *  - `erpCardFooter`   a footer row, usually `erp-form-actions`.
 *
 * ```html
 * <erp-card heading="Company" subheading="Legal details">
 *   <erp-icon-button erpCardActions icon="pencil" label="Edit company" />
 *   ...the content...
 *   <erp-form-actions erpCardFooter> ... </erp-form-actions>
 * </erp-card>
 * ```
 *
 * Use `padding="none"` when the content brings its own edges, such as a table.
 */
@Component({
  selector: 'erp-card',
  templateUrl: './card.html',
  styleUrl: './card.scss',
})
export class Card {
  readonly heading = input<string | undefined>(undefined);
  readonly subheading = input<string | undefined>(undefined);
  /** The level of the heading in the page's outline: 2 below the page title, 3 inside another card. */
  readonly headingLevel = input<2 | 3 | 4>(2);
  readonly padding = input<'md' | 'none'>('md');
  readonly variant = input<'raised' | 'flat'>('raised');
}
