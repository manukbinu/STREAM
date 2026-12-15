import { Component, computed, input, output } from '@angular/core';
import { FormGroup, ReactiveFormsModule } from '@angular/forms';
import { DatePicker, FormGrid, FormSection, FormSpan, RadioGroup, Select, TextInput } from '@erp/ui';
import type { Observable } from 'rxjs';
import { RfqBidDocuments } from './rfq-bid-documents';
import {
  ICV_ENTRIES,
  ICV_TYPE_OPTIONS,
  LOCAL_MANUFACTURER_OPTIONS,
  LOCAL_SOURCING_OPTIONS,
  PREQUALIFICATION_OPTIONS,
  type RfqBidDocument,
  type RfqBidDocumentKind,
} from './rfq-bid-models';

/**
 * The Bidder ICV tab: what the company answers the customer's bid sheet with at 3.11.1 to 3.11.8 (ICV is the in-country value). Its type, score, expiry date and three
 * confirmations are fields of the window's form (the group `bid`); the two entries that take a file are a table of their own. The three confirmations are long sentences, so they
 * are lists of choices and not selects, which would cut them; "Not answered" is how one is cleared. Everything is optional.
 */
@Component({
  selector: 'erp-rfq-bidder-icv',
  imports: [ReactiveFormsModule, DatePicker, FormGrid, FormSection, FormSpan, RadioGroup, RfqBidDocuments, Select, TextInput],
  template: `
    <ng-container [formGroup]="group()">
      <erp-form-grid>
        <erp-select label="3.11.1 Type" formControlName="bidderIcvType" [options]="types" clearable [placeholder]="placeholder()" [readonly]="!editable()" />
        <erp-text-input label="3.11.2 ICV certificate score (%)" formControlName="bidderIcvScore" inputmode="decimal" maxlength="6" autocomplete="off" [readonly]="!editable()" />
        <erp-date-picker label="3.11.4 ICV certificate expiry date" formControlName="icvCertificateExpiry" [readonly]="!editable()" />
        <erp-radio-group
          label="3.11.6 If bidding as a local manufacturer; provide your industrial license"
          formControlName="isLocalManufacturer"
          [options]="localManufacturer"
          erpFormSpan="full"
          [readonly]="!editable()"
        />
        <erp-radio-group
          label="3.11.7 Confirm you are prequalified in the ADNOC Commercial Directory for the items and product groups you have quoted for"
          formControlName="prequalification"
          [options]="prequalification"
          erpFormSpan="full"
          [readonly]="!editable()"
        />
        <erp-radio-group
          label="3.11.8 If bidding as a local manufacturer, confirm that products will be sourced from the UAE and that above 50% of the total cost is sourced from the UAE"
          formControlName="localSourcing"
          [options]="localSourcing"
          erpFormSpan="full"
          [readonly]="!editable()"
        />
      </erp-form-grid>
    </ng-container>

    <erp-form-section heading="Documents to attach" columns="1">
      <erp-rfq-bid-documents
        label="Documents of the bidder ICV"
        [entries]="entries"
        [documents]="documents()"
        [saved]="saved()"
        [fileUrl]="fileUrl()"
        [upload]="upload()"
        [editable]="editable()"
        (documentsChange)="documentsChange.emit($event)"
      />
    </erp-form-section>
  `,
  styles: `
    :host {
      display: block;
    }
  `,
})
export class RfqBidderIcv {
  /** The window's `bid` group: bidderIcvType, bidderIcvScore, icvCertificateExpiry, isLocalManufacturer, prequalification and localSourcing are the controls this tab binds. */
  readonly group = input.required<FormGroup>();
  readonly editable = input(false);
  /** All the bid's documents as the form holds them. */
  readonly documents = input.required<readonly RfqBidDocument[]>();
  readonly saved = input<readonly RfqBidDocument[]>([]);
  readonly fileUrl = input<((documentId: number) => string) | null>(null);
  readonly upload = input.required<(kind: RfqBidDocumentKind, file: File) => Observable<RfqBidDocument>>();
  readonly documentsChange = output<readonly RfqBidDocument[]>();

  /** What an empty choice says: the library's own "Select" is for a choice that can be made, and a choice that cannot says that nothing was answered. */
  protected readonly placeholder = computed(() => (this.editable() ? undefined : 'Not answered'));
  protected readonly types = ICV_TYPE_OPTIONS;
  protected readonly localManufacturer = LOCAL_MANUFACTURER_OPTIONS;
  protected readonly prequalification = PREQUALIFICATION_OPTIONS;
  protected readonly localSourcing = LOCAL_SOURCING_OPTIONS;
  protected readonly entries = ICV_ENTRIES;
}
