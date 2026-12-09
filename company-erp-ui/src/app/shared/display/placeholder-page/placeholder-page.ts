import { Component, inject, input } from '@angular/core';
import { UI_TEXT } from '../../ui-text';
import { EmptyState } from '../empty-state/empty-state';
import { Page } from '../page/page';
import { PageHeader } from '../page/page-header';

/**
 * The page of a menu entry whose screen is not built yet: the entry's own name as the title, and a plain statement that the area is
 * coming. The menu is built from what the server says the person may open, so an entry can exist before its screen does; this is what
 * it opens, so nobody lands on an error.
 *
 * ```html
 * <erp-placeholder-page heading="Roles" />
 * ```
 */
@Component({
  selector: 'erp-placeholder-page',
  imports: [EmptyState, Page, PageHeader],
  template: `
    <erp-page>
      <erp-page-header [heading]="heading()" />
      <erp-empty-state icon="construction" size="lg" [heading]="text.placeholderTitle" [description]="description() ?? text.placeholderDescription" />
    </erp-page>
  `,
  styles: ':host { display: block; }',
})
export class PlaceholderPage {
  protected readonly text = inject(UI_TEXT);

  /** The name of the menu entry, such as "Roles". */
  readonly heading = input.required<string>();
  /** What to say under "not built yet". Default: "This area is not built yet. It arrives in a later stage." */
  readonly description = input<string | undefined>(undefined);
}
