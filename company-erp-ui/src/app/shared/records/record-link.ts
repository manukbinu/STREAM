import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

/**
 * The name of a record in a list, as a link that opens it over the list (`?view=ID`, or `?edit=ID`). It is a real link, so it can be opened in
 * a new tab, copied and shared, and a screen reader says "link"; pressing it only changes the address, and the list's record routing opens the
 * modal ([`adr/0028`](../../../../docs/adr/0028-records-open-in-the-modal-from-the-address.md)). Other query parameters (page, sort, filters) stay.
 *
 * ```html
 * <erp-record-link [view]="company.id">{{ company.name }}</erp-record-link>
 * ```
 */
@Component({
  selector: 'erp-record-link',
  imports: [RouterLink],
  template: `<a class="link" [routerLink]="[]" [queryParams]="params()" queryParamsHandling="merge"><ng-content /></a>`,
  styleUrl: './record-link.scss',
})
export class RecordLink {
  /** The record to open for viewing. */
  readonly view = input<number | undefined>(undefined);
  /** The record to open for editing, instead. */
  readonly edit = input<number | undefined>(undefined);

  protected params(): Record<string, number | null> {
    const edit = this.edit();
    return edit !== undefined ? { edit, view: null } : { view: this.view() ?? null, edit: null };
  }
}
