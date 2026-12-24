import { NgTemplateOutlet } from '@angular/common';
import { Component, contentChildren, input } from '@angular/core';
import { DescriptionItem } from './description-item';

/** `auto` is one column below 32rem of the list's own width and two above, `fit` as many as the list has room for; the others are pinned. */
export type DescriptionColumns = 'auto' | 'fit' | 1 | 2;

/** `columns="2"` is the string "2" and `[columns]="2"` the number: both mean two. */
const toColumns = (value: DescriptionColumns | '1' | '2'): DescriptionColumns => (value === 'auto' || value === 'fit' ? value : Number(value) === 2 ? 2 : 1);

/**
 * A record read, not edited: terms and their values in a grid that follows its own width. For the View of something that is not a
 * form (a form shows its record by itself, in a modal that is in view mode), and for details that sit beside a list.
 *
 * ```html
 * <erp-description-list heading="Contact" columns="2">
 *   <erp-description-item label="Email" [value]="company.email" />
 *   <erp-description-item label="Status"><erp-status-badge tone="success" label="Active" /></erp-description-item>
 * </erp-description-list>
 * ```
 *
 * It is a real `<dl>`: each item a `<dt>` and a `<dd>`, so a screen reader can say "term, definition" and walk it. An item with no value says
 * "Not set". Values wrap (a long text, a web address), so the list is never wider than its room. It is flat: it is read.
 *
 * `heading` names a group of terms (a small heading over a hairline, as a section of a form has one); `headingLevel` is where it is in the
 * page's outline (3, below the title of a modal). `columns` is `auto` (one below 32rem of the list's own width, two above), `1`, `2` or `fit`: as many as
 * there is room for, for short facts over something wide that is what the window is for (a table), which they should not push out of sight.
 * It must be in a block context, not a flex or grid item that sizes to its content (it is size-contained, as a container must be).
 */
@Component({
  selector: 'erp-description-list',
  imports: [NgTemplateOutlet],
  templateUrl: './description-list.html',
  styleUrl: './description-list.scss',
  host: { '[attr.data-columns]': 'columns()' },
})
export class DescriptionList {
  readonly heading = input<string | undefined>(undefined);
  readonly headingLevel = input<2 | 3 | 4 | 5 | 6>(3);
  readonly columns = input<DescriptionColumns, DescriptionColumns | '1' | '2'>('auto', { transform: toColumns });

  protected readonly items = contentChildren(DescriptionItem);
}
