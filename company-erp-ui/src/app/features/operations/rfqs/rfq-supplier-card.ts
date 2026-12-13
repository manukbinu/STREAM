import { Component, computed, input, output } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MAIL_SETTINGS_ROUTE } from '@erp/core';
import { Alert, Button, Card, Checkbox, DataCell, DataColumn, DataTable, MenuButton, StatusBadge, Switch, TextInput, Textarea, Tooltip, formatInstant, toInstant, type MenuItem } from '@erp/ui';
import { startWith, switchMap } from 'rxjs';
import {
  BASIS_EXPLAINED,
  BASIS_LABELS,
  enquiryStatus,
  isLocked,
  quantityWords,
  type EnquiryLinePlan,
  type EnquirySupplierPlan,
} from './rfq-enquiry-models';

/** The controls of one supplier's card: whether it has words of its own, the words, and one flag for each of its lines (asked about it, or not). */
export interface SupplierControls {
  readonly own: FormControl<boolean>;
  readonly subject: FormControl<string>;
  readonly body: FormControl<string>;
  readonly lines: FormArray<FormControl<boolean>>;
}

export type SupplierGroup = FormGroup<SupplierControls>;

/** What a card says went wrong with what the person asked of it, and whether the way on is the person's own mail. */
export interface CardFailure {
  readonly text: string;
  readonly setup: boolean;
}

/** One line of the table: what the plan says of it, and where it is in the card. */
interface Row extends EnquiryLinePlan {
  readonly index: number;
  readonly quantityText: string;
}

/** The longest words the server takes. */
export const OWN_SUBJECT_MAX = 300;
export const OWN_BODY_MAX = 10_000;

const FORMATS: readonly MenuItem[] = [
  { id: 'xlsx', label: 'Excel (.xlsx)', icon: 'table' },
  { id: 'pdf', label: 'PDF', icon: 'file-text' },
];

/**
 * One supplier of the Suppliers tab, shown by its ID and by nothing else: where its enquiry stands, the lines it is asked about (the person can leave
 * lines out, not put others in), the words it is told (the RFQ's, or its own), what could be wrong with them, the sheet it will get, and Send.
 *
 * It decides nothing and keeps nothing: the tab gives it the supplier as the server described it and the controls the person's choices are in, and hears
 * what the person asked for (`preview`, `send`). Once an enquiry has gone, or is going, nothing in it can be changed.
 */
@Component({
  selector: 'erp-rfq-supplier-card',
  imports: [ReactiveFormsModule, RouterLink, Alert, Button, Card, Checkbox, DataCell, DataColumn, DataTable, MenuButton, StatusBadge, Switch, TextInput, Textarea, Tooltip],
  templateUrl: './rfq-supplier-card.html',
  styleUrl: './rfq-supplier-card.scss',
})
export class RfqSupplierCard {
  readonly supplier = input.required<EnquirySupplierPlan>();
  readonly group = input.required<SupplierGroup>();
  /** The person may change the plan. Without it the card is only looked at. */
  readonly editable = input(false);
  /** How many of its lines it is asked about, as decided now. */
  readonly asked = input(0);
  /** Something else is being done (a save, another enquiry on its way): nothing here can be started. */
  readonly busy = input(false);
  /** What is being done for this supplier: the sheet is being made, or the enquiry is being sent. */
  readonly working = input<'preview' | 'send' | null>(null);
  /** Mail can be sent as the person; where it cannot, Send says so and waits. */
  readonly mailReady = input(true);
  readonly failure = input<CardFailure | null>(null);

  /** The person wants to see the sheet, as Excel or as PDF. */
  readonly preview = output<'xlsx' | 'pdf'>();
  /** The person wants the enquiry to go. */
  readonly send = output<void>();

  protected readonly mailSettings = MAIL_SETTINGS_ROUTE;
  protected readonly formats = FORMATS;
  protected readonly ownSubjectMax = OWN_SUBJECT_MAX;
  protected readonly ownBodyMax = OWN_BODY_MAX;

  protected readonly status = computed(() => enquiryStatus(this.supplier().status));
  /** It has gone or is going: nothing in it can be changed. */
  protected readonly locked = computed(() => isLocked(this.supplier()));
  protected readonly sent = computed(() => this.supplier().status === 'sent');
  protected readonly frozen = computed(() => !this.editable() || this.locked());
  protected readonly rows = computed<readonly Row[]>(() =>
    this.supplier().lines.map((line, index) => ({ ...line, index, quantityText: quantityWords(line.quantity, line.unitCode) })),
  );
  protected readonly sentOn = computed(() => {
    const moment = toInstant(this.supplier().sentAt);
    return moment === null ? null : formatInstant(moment);
  });
  /** The person asked for words of its own for this supplier. */
  protected readonly own = toSignal(
    toObservable(this.group).pipe(switchMap((group) => group.controls.own.valueChanges.pipe(startWith(group.controls.own.value)))),
    { initialValue: false },
  );
  /** The lines it is asked about is more than none, so there is something to send. */
  protected readonly sendable = computed(() => this.supplier().canBeSent && !this.sent() && this.asked() > 0);
  protected readonly sendLabel = computed(() => (this.supplier().status === 'failed' ? 'Send again' : 'Send'));
  /** Why Send waits, when it does and the person could not otherwise tell. */
  protected readonly sendNote = computed(() => {
    if (this.sent() || !this.supplier().canBeSent) {
      return null;
    }
    if (this.asked() === 0) {
      return 'Choose at least one line to ask about.';
    }
    return this.mailReady() ? null : 'Mail cannot be sent as you yet.';
  });
  /** The sheet can be had only for an enquiry that has been saved; saving it is what the tab does first, for a person who may. */
  protected readonly previewItems = computed<readonly MenuItem[]>(() => {
    const unsaved = this.supplier().enquiryId === null && !this.editable();
    return FORMATS.map((format) => (unsaved ? { ...format, disabled: true, description: 'Not saved yet' } : format));
  });

  protected lineControl(index: number): FormControl<boolean> {
    return this.group().controls.lines.at(index);
  }

  protected lineName(row: Row): string {
    return `Ask supplier ${this.supplier().supplierCode} about line ${row.lineNumber}`;
  }

  protected rowKey = (row: Row): number => row.rfqLineId;

  /** How the supplier was found for the line, shortly, and in full for the tooltip. */
  protected basisLabel(row: Row): string {
    return row.basis === null ? '' : BASIS_LABELS[row.basis];
  }

  protected basisTitle(row: Row): string {
    return row.basis === null ? '' : BASIS_EXPLAINED[row.basis];
  }

  protected onPreview(format: string): void {
    this.preview.emit(format === 'pdf' ? 'pdf' : 'xlsx');
  }
}
