import { Component, computed } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormGroup, ReactiveFormsModule, Validators, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { requiredText, textOrNull } from '@erp/core/records';
import { Button, DescriptionItem, DescriptionList, FormGrid, FormModal, FormSpan, TextInput, Textarea, injectModal, provideValidationMessages, type FormSaveResult } from '@erp/ui';
import { unitPriceWords } from '../cost-sheets/cost-sheet-models';
import { deliveryWords, quantityWords } from '../price-comparisons/comparison-models';
import { filled } from '../record-parts/form-parts';
import {
  MAX_ITEM_DESCRIPTION,
  MAX_ITEM_MAKE,
  MAX_ITEM_PART_NUMBER,
  MAX_ITEM_SPECIFICATION,
  MAX_PROPOSAL_DELIVERY_DAYS,
  parseDeliveryDays,
  saysTheSame,
  type ProposalFigures,
  type ProposalItem,
  type ProposalWording,
} from './proposal-models';

/** What the window is opened with: the item as the customer reads it now, saved or not. */
export interface ProposalItemData {
  readonly item: ProposalItem;
  readonly figures: Pick<ProposalFigures, 'currency' | 'decimals'>;
}

const deliveryDays: ValidatorFn = (control): ValidationErrors | null =>
  String(control.value ?? '').trim() === '' || parseDeliveryDays(String(control.value)) !== null ? null : { deliveryDays: true };

/** The words a line of text says, with its line ends as the server keeps them. */
const lines = (text: string): string | null => textOrNull(text.replaceAll('\r\n', '\n'));

/**
 * How one item reads in the proposal: its description and specification, the make and part number that are offered, and the delivery time. It opens with what the customer reads now, and what stands there by
 * itself can be put back. The quantity and the price are those of the approved cost sheet, so they are only shown.
 *
 * Its Save puts it in the table; the proposal's own Save keeps it.
 */
@Component({
  selector: 'erp-proposal-item-dialog',
  imports: [ReactiveFormsModule, Button, DescriptionItem, DescriptionList, FormGrid, FormModal, FormSpan, TextInput, Textarea],
  providers: [provideValidationMessages({ deliveryDays: () => `Enter a number of days from 0 to ${MAX_PROPOSAL_DELIVERY_DAYS}, or nothing.` })],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the table">
      <erp-description-list class="part" columns="fit">
        @if (item.customerLineReference; as reference) {
          <erp-description-item label="Customer line" [value]="reference" />
        }
        @if (item.materialNumber; as number) {
          <erp-description-item label="Material number" [value]="number" />
        }
        <erp-description-item label="Quantity" [value]="quantity" />
        <erp-description-item label="Unit price" [value]="price" />
      </erp-description-list>

      <erp-form-grid>
        <erp-text-input erpFormSpan="full" label="Description" formControlName="description" autocomplete="off" [maxlength]="maxDescription" [hint]="hints().description" />
        <erp-textarea erpFormSpan="full" label="Specification" formControlName="specification" [rows]="5" [maxlength]="maxSpecification" [hint]="hints().specification" />
        <erp-text-input label="Make" formControlName="manufacturer" autocomplete="off" [maxlength]="maxMake" [hint]="hints().manufacturer" />
        <erp-text-input label="Part number" formControlName="partNumber" autocomplete="off" [maxlength]="maxPartNumber" [hint]="hints().partNumber" />
        <erp-text-input label="Delivery time (days)" formControlName="deliveryDays" inputmode="numeric" autocomplete="off" [hint]="hints().deliveryDays" />
      </erp-form-grid>

      @if (changed()) {
        <erp-button erpFormModalActions icon="undo-2" (action)="putBack()">Put back what was offered</erp-button>
      }
    </erp-form-modal>
  `,
  styles: `
    .part {
      display: block;
      margin-block-end: var(--erp-space-4);
    }
  `,
})
export class ProposalItemDialog {
  private readonly data = injectModal<ProposalItemData, ProposalWording>().data;
  protected readonly item = this.data.item;
  /** What stands there by itself. */
  private readonly offered: ProposalWording = this.item.offered ?? this.item;

  protected readonly maxDescription = MAX_ITEM_DESCRIPTION;
  protected readonly maxSpecification = MAX_ITEM_SPECIFICATION;
  protected readonly maxMake = MAX_ITEM_MAKE;
  protected readonly maxPartNumber = MAX_ITEM_PART_NUMBER;
  protected readonly quantity = quantityWords(this.item);
  protected readonly price = !this.item.isOffered
    ? 'Not quoted'
    : this.item.unitPrice === null
      ? 'Not known until the cost sheet is approved'
      : `${this.data.figures.currency ?? ''} ${unitPriceWords(this.item.unitPrice, this.data.figures)}`.trim();

  protected readonly form = new FormGroup({
    description: filled(this.item.description, requiredText, Validators.maxLength(MAX_ITEM_DESCRIPTION)),
    specification: filled(this.item.specification ?? '', Validators.maxLength(MAX_ITEM_SPECIFICATION)),
    manufacturer: filled(this.item.manufacturer ?? '', Validators.maxLength(MAX_ITEM_MAKE)),
    partNumber: filled(this.item.partNumber ?? '', Validators.maxLength(MAX_ITEM_PART_NUMBER)),
    deliveryDays: filled(this.item.deliveryDays === null ? '' : String(this.item.deliveryDays), deliveryDays),
  });
  private readonly typed = toSignal(this.form.valueChanges);

  /** What is on screen, as the customer would read it. */
  private readonly reading = computed<ProposalWording>(() => {
    this.typed();
    const value = this.form.getRawValue();
    return {
      description: value.description.trim(),
      specification: lines(value.specification),
      manufacturer: textOrNull(value.manufacturer),
      partNumber: textOrNull(value.partNumber),
      deliveryDays: parseDeliveryDays(value.deliveryDays),
    };
  });

  /** What stood there before a person changed it, under each field that says something else now. */
  protected readonly hints = computed<Readonly<Record<keyof ProposalWording, string | undefined>>>(() => {
    const [now, before] = [this.reading(), this.offered];
    const was = (name: keyof ProposalWording, words: string | null): string | undefined => (now[name] === before[name] ? undefined : `It was: ${words ?? 'empty'}`);
    return {
      description: was('description', before.description),
      specification: now.specification === before.specification ? undefined : 'Changed for this proposal.',
      manufacturer: was('manufacturer', before.manufacturer) ?? 'Leave it empty, and the customer is not told the make.',
      partNumber: was('partNumber', before.partNumber),
      deliveryDays: was('deliveryDays', before.deliveryDays === null ? null : deliveryWords(before.deliveryDays)) ?? '0 is from stock.',
    };
  });
  protected readonly changed = computed(() => !saysTheSame(this.reading(), this.offered));

  protected putBack(): void {
    this.form.setValue({
      description: this.offered.description,
      specification: this.offered.specification ?? '',
      manufacturer: this.offered.manufacturer ?? '',
      partNumber: this.offered.partNumber ?? '',
      deliveryDays: this.offered.deliveryDays === null ? '' : String(this.offered.deliveryDays),
    });
    this.form.markAsDirty();
  }

  protected readonly save = (): Promise<FormSaveResult<ProposalWording>> => Promise.resolve({ ok: true, value: this.reading() });
}
