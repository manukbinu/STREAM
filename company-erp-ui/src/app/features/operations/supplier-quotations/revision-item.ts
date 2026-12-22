import { Component, ElementRef, afterNextRender, computed, inject, input, output, viewChild } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, textOrNull } from '@erp/core/records';
import {
  Button,
  CancelButton,
  Card,
  DatePicker,
  FormActions,
  FormGrid,
  FormSpan,
  Lookup,
  Select,
  TextInput,
  Textarea,
  focusFirstInvalid,
  formatDate,
  provideValidationMessages,
  type LookupSearch,
  type SelectOption,
} from '@erp/ui';
import { map, tap } from 'rxjs';
import type { ItemChoice, UnitChoice } from '../rfqs/rfq-models';
import { RfqsApi } from '../rfqs/rfqs-api';
import { QUOTATION_MESSAGES, quantity } from './quotation-answers';
import { MAX_DESCRIPTION, MAX_MANUFACTURER, MAX_PART_NUMBER, MAX_SPECIFICATION, parseQuantity, quantityOf } from './quotation-models';
import type { AskedItem, RevisionRow } from './revision-rows';

/** The fields of one item of a revision: filled with what is asked of it now, or empty for one that is added. */
export function revisionItemFields(item: AskedItem | null) {
  return new FormGroup({
    itemId: new FormControl<number | null>(null),
    description: new FormControl(item?.description ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(MAX_DESCRIPTION)] }),
    quantity: new FormControl(item === null ? '' : String(item.quantity), { nonNullable: true, validators: [requiredText, quantity] }),
    unitId: new FormControl<number | null>(item?.unitId ?? null),
    requiredDate: new FormControl<string | null>(item?.requiredDate ?? null),
    manufacturerName: new FormControl(item?.manufacturerName ?? '', { nonNullable: true, validators: [Validators.maxLength(MAX_MANUFACTURER)] }),
    partNumber: new FormControl(item?.partNumber ?? '', { nonNullable: true, validators: [Validators.maxLength(MAX_PART_NUMBER)] }),
    specification: new FormControl(item?.specification ?? '', { nonNullable: true, validators: [Validators.maxLength(MAX_SPECIFICATION)] }),
  });
}

/** An item that is being changed or added. */
export interface OpenItem {
  /** The row it is of; null for an item that is added. */
  readonly row: RevisionRow | null;
  readonly fields: ReturnType<typeof revisionItemFields>;
}

/**
 * One item of a revision that is being made: how much of it is asked for, by when, and what it has to be. An item that is added can be one of the company's own, which fills in what is known of it,
 * or only be described. It stands in the revision's window, in the place of the table of items: that window is over the quotation's already, and a third is one too many (docs/adr/0015).
 *
 * Its button puts the item in the revision, and nothing is sent. So does Enter in a line of text, which elsewhere in a window saves the whole of it.
 */
@Component({
  selector: 'erp-revision-item',
  imports: [ReactiveFormsModule, Button, CancelButton, Card, DatePicker, FormActions, FormGrid, FormSpan, Lookup, Select, TextInput, Textarea],
  providers: [provideValidationMessages(QUOTATION_MESSAGES)],
  host: { '(keydown.enter)': 'onEnter($event)' },
  template: `
    <erp-card variant="flat" role="group" [attr.aria-label]="heading()" [heading]="heading()" [headingLevel]="4" [subheading]="before()">
      <erp-form-grid [formGroup]="open().fields">
        @if (adding()) {
          <erp-lookup
            label="Item"
            formControlName="itemId"
            placeholder="Search by ID or name"
            icon="package"
            hint="One of your own items, if it is one. It fills in the description and the unit."
            [search]="findItems"
            (valueChange)="fillIn($event)"
            erpFormSpan="full"
          />
        }
        <erp-text-input #description label="Description" formControlName="description" [maxlength]="maxDescription" autocomplete="off" erpFormSpan="full" />
        <erp-text-input label="Quantity" formControlName="quantity" inputmode="decimal" autocomplete="off" />
        <erp-select label="Unit" formControlName="unitId" searchable clearable [options]="unitOptions()" />
        <erp-date-picker label="Needed by" formControlName="requiredDate" />
        <erp-text-input label="Manufacturer" formControlName="manufacturerName" [maxlength]="maxManufacturer" autocomplete="off" />
        <erp-text-input label="Part number" formControlName="partNumber" [maxlength]="maxPartNumber" autocomplete="off" />
        <erp-textarea label="Specification" formControlName="specification" [rows]="5" [maxlength]="maxSpecification" counter erpFormSpan="full" />
      </erp-form-grid>

      <erp-form-actions erpCardFooter>
        <erp-cancel-button [label]="adding() ? 'Cancel adding an item' : 'Cancel changing this item'" (action)="cancelled.emit()" />
        <erp-button [icon]="adding() ? 'plus' : 'check'" (action)="finish()">{{ adding() ? 'Add item' : 'Change item' }}</erp-button>
      </erp-form-actions>
    </erp-card>
  `,
})
export class RevisionItem {
  private readonly api = inject(RfqsApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly open = input.required<OpenItem>();
  /** The company's units of measure that are offered. */
  readonly units = input<readonly UnitChoice[]>([]);

  /** The person is done with it: what is asked of the item now. */
  readonly done = output<AskedItem>();
  /** The person leaves it as it was. */
  readonly cancelled = output<void>();

  protected readonly maxDescription = MAX_DESCRIPTION;
  protected readonly maxManufacturer = MAX_MANUFACTURER;
  protected readonly maxPartNumber = MAX_PART_NUMBER;
  protected readonly maxSpecification = MAX_SPECIFICATION;

  private readonly item = computed(() => this.open().row?.now ?? null);
  protected readonly adding = computed(() => this.open().row === null);
  protected readonly heading = computed(() => {
    const { row } = this.open();
    return row === null ? 'Add item' : row.before === null ? 'Change the added item' : `Change item ${row.before.number}`;
  });
  /** What the version before asked for, in short, so that it need not be remembered. */
  protected readonly before = computed(() => {
    const before = this.open().row?.before ?? null;
    return before === null ? undefined : `Asked before: ${quantityOf(before)}${before.requiredDate === null ? '' : `, needed by ${formatDate(before.requiredDate)}`}`;
  });

  /** The items the search has offered, by id: what is chosen is known by more than its label. */
  private readonly offered = new Map<number, ItemChoice>();
  protected readonly findItems: LookupSearch<number> = (term) =>
    this.api.findItems(term).pipe(
      tap((items) => items.forEach((item) => this.offered.set(item.id, item))),
      map((items) => items.map((item) => ({ value: item.id, label: `${item.code} — ${item.name}` }))),
    );

  /** The units on offer by their code, and the one the item has even when it is no longer offered. */
  protected readonly unitOptions = computed<readonly SelectOption<number>[]>(() => {
    const offered = this.units().map((unit) => ({ value: unit.id, label: unit.code, description: unit.name }));
    const held = this.item()?.unitId ?? null;
    return held === null || offered.some((option) => option.value === held) ? offered : [...offered, { value: held, label: this.item()?.unitCode ?? String(held) }];
  });

  private readonly lookup = viewChild(Lookup);
  private readonly description = viewChild.required<TextInput>('description');

  constructor() {
    // It takes the place of what the person pressed, so the keyboard goes on in it.
    afterNextRender(() => (this.lookup() ?? this.description()).focus());
  }

  /** What is not filled in yet, the item has: its name for a description, and its unit. */
  protected fillIn(id: number | null): void {
    const item = id === null ? undefined : this.offered.get(id);
    if (item === undefined) {
      return;
    }
    const { description, unitId } = this.open().fields.controls;
    if (description.value.trim() === '') {
      description.setValue(item.name.slice(0, MAX_DESCRIPTION));
    }
    if (unitId.value === null && item.unitId !== null) {
      unitId.setValue(item.unitId);
    }
  }

  protected onEnter(event: Event): void {
    // Enter in a list that is open is the list's, and has been dealt with by now; while a word is being composed it ends the word.
    if (event.target instanceof HTMLInputElement && !event.defaultPrevented && !(event as KeyboardEvent).isComposing) {
      event.preventDefault();
      this.finish();
    }
  }

  protected finish(): void {
    const item = this.take();
    if (item !== null) {
      this.done.emit(item);
    }
  }

  /** What is asked of the item now; null when something in it is wrong, which is then shown and has the keyboard. */
  take(): AskedItem | null {
    const { fields } = this.open();
    fields.markAllAsTouched();
    if (fields.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return null;
    }

    const value = fields.getRawValue();
    const item = this.item();
    const itemId = item === null ? value.itemId : item.itemId;
    return {
      itemId,
      itemCode: item === null ? (itemId === null ? null : (this.offered.get(itemId)?.code ?? null)) : item.itemCode,
      description: value.description.trim(),
      specification: textOrNull(value.specification),
      manufacturerName: textOrNull(value.manufacturerName),
      partNumber: textOrNull(value.partNumber),
      quantity: parseQuantity(value.quantity) as number,
      unitId: value.unitId,
      unitCode: this.unitOptions().find((option) => option.value === value.unitId)?.label ?? null,
      requiredDate: value.requiredDate,
    };
  }
}
