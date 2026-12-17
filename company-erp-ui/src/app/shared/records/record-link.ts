import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

/**
 * The name of a record in a list, as a link that opens it over the list (`?view=ID`, or `?edit=ID`). It is a real link, so it can be opened in
 * a new tab, copied and shared, and a screen reader says "link"; pressing it only changes the address, and the list's record routing opens the
 * modal ([`adr/0028`](../../../../docs/adr/0028-records-open-in-the-modal-from-the-address.md)). Other query parameters (page, sort, filters) stay.
 *
 * Drawn somewhere other than the record's own list (a dashboard that names the newest records), it says which list the record opens over (`list`), and
 * then carries nothing of the page it is on.
 *
 * ```html
 * <erp-record-link [view]="company.id">{{ company.name }}</erp-record-link>
 * <erp-record-link list="/operations/rfqs" [view]="rfq.id">{{ rfq.number }}</erp-record-link>
 * ```
 */
@Component({
  selector: 'erp-record-link',
  imports: [RouterLink],
  template: `<a class="link" [routerLink]="list() ?? []" [queryParams]="params()" [queryParamsHandling]="list() === undefined ? 'merge' : 'replace'"><ng-content /></a>`,
  styleUrl: './record-link.scss',
})
export class RecordLink {
  /** The record to open for viewing. */
  readonly view = input<number | undefined>(undefined);
  /** The record to open for editing, instead. */
  readonly edit = input<number | undefined>(undefined);
  /** The list the record opens over, as an absolute path, when the link is not on that list's own page. Default: the page the link is on. */
  readonly list = input<string | undefined>(undefined);

  protected params(): Record<string, number | null> {
    const edit = this.edit();
    return edit !== undefined ? { edit, view: null } : { view: this.view() ?? null, edit: null };
  }
}
