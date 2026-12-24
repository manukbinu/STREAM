import { Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ApiError, supplierLabel } from '@erp/core';
import { Alert, FormSection, Skeleton, StatusBadge } from '@erp/ui';
import type { ItemSupplier, SupplyBasis } from './item-models';
import { ItemsApi } from './items-api';

/** Said after the sentence of a level when the item's own manufacturers are in the list as well. */
const MANUFACTURERS_TOO = "The item's own manufacturers that have an email address are asked as well, and are in this list.";

/** What is said of where the suppliers were found. Nobody found is `none`. */
const BASIS_SENTENCES: Readonly<Record<SupplyBasis | 'none', string>> = {
  item: 'These are the suppliers named on this item.',
  manufacturer:
    'No supplier is named on this item, so these are the suppliers that deal in one of its manufacturers.',
  manufacturer_self:
    'No supplier is named on this item and none deals in its manufacturers, so these are its own manufacturers, each asked directly because it has an email address.',
  sub_group:
    'No supplier is named on this item or its manufacturers, so these are the suppliers that deal in its sub group.',
  main_group:
    'No supplier is named on this item, its manufacturers or its sub group, so these are the suppliers that deal in its main group.',
  none: 'No supplier is found for this item yet. Name a supplier here, or link suppliers to the manufacturer or to a main group or sub group on the Supplier window.',
};

/**
 * Who an enquiry for an item goes to, as the server works it out: the suppliers named on the item, else the ones that deal in its
 * manufacturer, else the ones that deal in its sub group, else the ones that deal in its main group; and, beside the suppliers named or the ones that deal in its manufacturers, the item's
 * own manufacturers (suppliers of the Manufacturer category) that have an email address, which are the only ones asked when nobody else is. It is read, not edited, and a supplier is shown
 * by its ID and name. It is read from the saved item, so it is read again when `reload` changes (the item has just been saved).
 */
@Component({
  selector: 'erp-item-suppliers',
  imports: [Alert, FormSection, Skeleton, StatusBadge],
  template: `
    <erp-form-section heading="Who is asked about this item" [description]="sentence()" columns="1">
      <div class="who" [attr.aria-busy]="loading() ? 'true' : null">
        @if (failure(); as message) {
          <erp-alert tone="warning" heading="Who is asked could not be worked out">{{ message }}</erp-alert>
        } @else if (loading()) {
          <erp-skeleton shape="line" width="40%" />
          <span class="visually-hidden">Loading</span>
        } @else if (suppliers().length > 0) {
          <ul class="ids" role="list" aria-label="Suppliers asked">
            @for (supplier of suppliers(); track supplier.id) {
              <li><erp-status-badge tone="info" [label]="label(supplier)" /></li>
            }
          </ul>
        }
        @if (unsaved()) {
          <p class="note">This is as the item was last saved. It changes when you save.</p>
        }
      </div>
    </erp-form-section>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }

    .who {
      display: grid;
      gap: var(--erp-space-3);
    }

    .ids {
      display: flex;
      flex-wrap: wrap;
      gap: var(--erp-space-2);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .visually-hidden {
      position: absolute;
      width: 1px;
      height: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class ItemSuppliers {
  private readonly api = inject(ItemsApi);

  /** The saved item. */
  readonly itemId = input.required<number>();
  /** Changes when the item has been saved: who is asked is read again. */
  readonly reload = input(0);
  /** What the form says about the suppliers differs from what is saved, so what is shown here is out of date until it is saved. */
  readonly unsaved = input(false);

  private readonly resolution = rxResource({
    params: () => ({ id: this.itemId(), reload: this.reload() }),
    stream: ({ params }) => this.api.suppliersOf(params.id),
  });

  protected readonly label = supplierLabel;
  protected readonly loading = computed(() => this.resolution.isLoading() && !this.resolution.hasValue());
  protected readonly failure = computed(() => {
    const error = this.resolution.error();
    return error === undefined ? null : ApiError.from(error).message;
  });
  protected readonly suppliers = computed<readonly ItemSupplier[]>(() => (this.resolution.hasValue() ? this.resolution.value().suppliers : []));
  /** The sentence that says where they were found; nothing while it is not known. */
  protected readonly sentence = computed<string | undefined>(() => {
    if (!this.resolution.hasValue() || this.failure() !== null) {
      return undefined;
    }

    const found = this.resolution.value();
    const sentence = BASIS_SENTENCES[found.basis ?? 'none'];
    // The item's own manufacturers that have an email address are asked beside the suppliers found at the level the sentence names.
    const alsoItsManufacturers = found.basis !== null && found.basis !== 'manufacturer_self' && (found.manufacturerSupplierIds?.length ?? 0) > 0;
    return alsoItsManufacturers ? `${sentence} ${MANUFACTURERS_TOO}` : sentence;
  });
}
