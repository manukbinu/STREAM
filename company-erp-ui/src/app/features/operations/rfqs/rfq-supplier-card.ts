import { Component, computed, inject, input, output } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import {
  Alert,
  Button,
  Card,
  Checkbox,
  DataCell,
  DataColumn,
  DataTable,
  MenuButton,
  ModalRef,
  PERMISSION_CHECKER,
  RecordLink,
  StatusBadge,
  Switch,
  TextInput,
  Textarea,
  Tooltip,
  formatInstant,
  toInstant,
  type MenuItem,
} from '@erp/ui';
import { startWith, switchMap } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { QUOTATION_STATUSES, versionName } from '../supplier-quotations/quotation-models';
import {
  BASIS_EXPLAINED,
  BASIS_LABELS,
  enquiryStatus,
  isLocked,
  planSupplierLabel,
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

/** What a card says went wrong with what the person asked of it. */
export interface CardFailure {
  readonly text: string;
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
 * One supplier of the Suppliers tab, shown by its ID and name: where its enquiry stands, the lines it is asked about (the person can leave
 * lines out, not put others in), the words it is told (the RFQ's, or its own), what could be wrong with them, the sheet it will get, and Send. Once the supplier has
 * a quotation for the RFQ, the card names it, and it opens from there.
 *
 * It decides nothing and keeps nothing: the tab gives it the supplier as the server described it and the controls the person's choices are in, and hears
 * what the person asked for (`preview`, `send`). Once an enquiry has gone, or is going, nothing in it can be changed; one that came back can be sent again as it is.
 */
@Component({
  selector: 'erp-rfq-supplier-card',
  imports: [ReactiveFormsModule, Alert, Button, Card, Checkbox, DataCell, DataColumn, DataTable, MenuButton, RecordLink, StatusBadge, Switch, TextInput, Textarea, Tooltip],
  templateUrl: './rfq-supplier-card.html',
  styleUrl: './rfq-supplier-card.scss',
})
export class RfqSupplierCard {
  private readonly permissions = inject(PERMISSION_CHECKER);
  /** The window the card is in, which knows whether anything in it is unsaved. */
  private readonly window = inject(ModalRef, { optional: true });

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
  /** The company's mailbox can send; where it cannot, Send says so and waits. */
  readonly mailReady = input(true);
  readonly failure = input<CardFailure | null>(null);

  /** The person wants to see the sheet, as Excel or as PDF. */
  readonly preview = output<'xlsx' | 'pdf'>();
  /** The person wants the enquiry to go. */
  readonly send = output<void>();

  protected readonly formats = FORMATS;
  protected readonly ownSubjectMax = OWN_SUBJECT_MAX;
  protected readonly ownBodyMax = OWN_BODY_MAX;

  protected readonly label = computed(() => planSupplierLabel(this.supplier()));
  protected readonly status = computed(() => enquiryStatus(this.supplier().status));
  /** It has gone or is going: nothing in it can be changed. */
  protected readonly locked = computed(() => isLocked(this.supplier()));
  protected readonly sent = computed(() => this.supplier().status === 'sent');
  /** It went, and came back: it is with nobody. */
  protected readonly cameBack = computed(() => this.supplier().status === 'undelivered');
  protected readonly frozen = computed(() => !this.editable() || this.locked());
  protected readonly rows = computed<readonly Row[]>(() =>
    this.supplier().lines.map((line, index) => ({ ...line, index, quantityText: quantityWords(line.quantity, line.unitCode) })),
  );
  /** Some line asks for a certificate, so the table has a column for them. */
  protected readonly certified = computed(() => this.supplier().lines.some((line) => line.certificateCodes.length > 0));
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
  protected readonly sendLabel = computed(() => (['failed', 'undelivered', 'sending'].includes(this.supplier().status) ? 'Send again' : 'Send'));
  /** Why Send waits, when it does and the person could not otherwise tell; and what it does for one that is on its way. */
  protected readonly sendNote = computed(() => {
    if (this.sent() || !this.supplier().canBeSent) {
      return null;
    }
    if (this.asked() === 0) {
      return 'Choose at least one line to ask about.';
    }
    if (!this.mailReady()) {
      return 'Nothing can be sent yet. Why is said at the top.';
    }
    return this.supplier().status === 'sending' && this.failure() === null ? 'It is on its way. If it still is in a few minutes, send it again: one that has gone does not go twice.' : null;
  });
  /** What the supplier answered, in words: "SQ-26-00001, Revision 1". */
  protected readonly quotation = computed(() => {
    const quotation = this.supplier().quotation;
    return quotation === null ? null : { ...quotation, version: versionName(quotation.latestRevision), standing: QUOTATION_STATUSES[quotation.status] };
  });
  /** It can be opened from here: by a person who may see quotations, and while a way out of the window would lose nothing. */
  protected readonly quotationLinked = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.supplierQuotation.view) && !this.busy() && !(this.window?.dirty() ?? false));
  /** The sheet can be had only for an enquiry that has been saved; saving it is what the tab does first, for a person who may. */
  protected readonly previewItems = computed<readonly MenuItem[]>(() => {
    const unsaved = this.supplier().enquiryId === null && !this.editable();
    return FORMATS.map((format) => (unsaved ? { ...format, disabled: true, description: 'Not saved yet' } : format));
  });

  protected lineControl(index: number): FormControl<boolean> {
    return this.group().controls.lines.at(index);
  }

  protected lineName(row: Row): string {
    return `Ask supplier ${this.label()} about line ${row.lineNumber}`;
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
