import { Component, computed, input, output } from '@angular/core';
import { FormGroup, ReactiveFormsModule } from '@angular/forms';
import { FormGrid, FormSection, FormSpan, Select, TextInput, Textarea } from '@erp/ui';
import type { Observable } from 'rxjs';
import { RfqBidDocuments } from './rfq-bid-documents';
import { BIDDING_AS_OPTIONS, TECHNICAL_ENTRIES, YES_NO_OPTIONS, type RfqBidDocument, type RfqBidDocumentKind } from './rfq-bid-models';

/**
 * The Technical details tab: what the company answers the customer's bid sheet with at 3.1 to 3.10. The four answers are fields of the window's form (the group `bid`), and the six
 * entries that take a file are a table of their own. Nothing here is read from the customer's file: a person types it, after the RFQ has been imported. Everything is optional.
 */
@Component({
  selector: 'erp-rfq-technical-details',
  imports: [ReactiveFormsModule, FormGrid, FormSection, FormSpan, RfqBidDocuments, Select, TextInput, Textarea],
  template: `
    <ng-container [formGroup]="group()">
      <erp-form-grid>
        <erp-select label="3.1 Representing Agent / Direct Bidding" formControlName="biddingAs" [options]="biddingAs" clearable [placeholder]="placeholder()" [readonly]="!editable()" />
        <erp-select label="3.5 Technical offer has deviation" formControlName="hasTechnicalDeviation" [options]="yesNo" clearable [placeholder]="placeholder()" [readonly]="!editable()" />
        <erp-text-input label="3.6 Bid validity (in days)" formControlName="bidValidityDays" inputmode="numeric" maxlength="3" autocomplete="off" [readonly]="!editable()" />
        <erp-textarea
          label="3.2 Special instructions to the bidder"
          formControlName="specialInstructions"
          [rows]="3"
          [maxlength]="2000"
          counter
          erpFormSpan="full"
          [readonly]="!editable()"
        />
      </erp-form-grid>
    </ng-container>

    <erp-form-section heading="Documents to attach" columns="1">
      <erp-rfq-bid-documents
        label="Documents of the technical details"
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
export class RfqTechnicalDetails {
  /** The window's `bid` group: biddingAs, hasTechnicalDeviation, bidValidityDays and specialInstructions are the controls this tab binds. */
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
  protected readonly biddingAs = BIDDING_AS_OPTIONS;
  protected readonly yesNo = YES_NO_OPTIONS;
  protected readonly entries = TECHNICAL_ENTRIES;
}
