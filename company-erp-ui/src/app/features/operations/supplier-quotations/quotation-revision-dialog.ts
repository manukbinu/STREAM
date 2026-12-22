import { Component, computed, inject, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, FormRecord, ReactiveFormsModule, Validators, type ValidatorFn } from '@angular/forms';
import { ApiError } from '@erp/core';
import { requiredText, textOrNull } from '@erp/core/records';
import {
  Checkbox,
  ConfirmService,
  DatePicker,
  FormModal,
  FormSection,
  FormSpan,
  RadioGroup,
  TextInput,
  Textarea,
  formatDate,
  injectModal,
  provideValidationMessages,
  type FormSaveResult,
  type RadioOption,
} from '@erp/ui';
import { catchError, firstValueFrom, map, merge, of, startWith } from 'rxjs';
import { joinNames, sentence, supplierLabel } from '../record-parts/supplier-name';
import { holdsRfqNumber } from '../rfqs/rfq-enquiry-models';
import type { UnitChoice } from '../rfqs/rfq-models';
import { RfqsApi } from '../rfqs/rfqs-api';
import { QUOTATION_MESSAGES, currencyCode, inCapitals } from './quotation-answers';
import {
  MAX_DELIVERY_TERMS,
  MAX_REVISION_BODY,
  MAX_REVISION_SUBJECT,
  supplierOf,
  versionName,
  type AddRevisionInput,
  type MadeRevisions,
  type QuotationDetail,
  type RevisionDraft,
  type RevisionOther,
} from './quotation-models';
import { NEEDS_ACKNOWLEDGEMENT, quotationRefusal } from './quotation-words';
import { QuotationsApi } from './quotations-api';
import { RevisionItems } from './revision-items';
import { asksForSomething, revisionLinesOf, rowsOf, type RevisionRow } from './revision-rows';

/** What the window is opened with. */
export interface RevisionDialogData {
  readonly quotation: QuotationDetail;
  readonly draft: RevisionDraft;
  /** The person may change supplier quotations: only then can a revision be kept without sending it. */
  readonly mayRecord: boolean;
}

/** What it closes with: what was made. Nothing has been sent yet: that is the quotation's window's to do, supplier by supplier. */
export interface RevisionDialogResult {
  readonly made: MadeRevisions;
  /** The person was told where the customer is named, and said that it goes as it is. */
  readonly acknowledged: boolean;
}

type Sending = 'send' | 'record';

/** The words a message says the day to reply by in, as the server writes them into the text it starts with. */
export const replyByWords = (day: string | null): string => (day === null ? 'as soon as possible' : `by ${formatDate(day, 'long')}`);

/**
 * The message with another day to reply by in it. Only the words the text started with are followed: a message in which the person has written about the day in their own way is theirs, and stays
 * as it is.
 */
export function withReplyBy(message: string, before: string | null, now: string | null): string {
  const was = replyByWords(before);
  return message.split(was).length === 2 ? message.replace(was, () => replyByWords(now)) : message;
}

/**
 * The words of the server about the items, which have no field to stand beside, told by the item they are about ("lines[2].quantity" is "Item 3: ..."); the message is `note` when the revision is
 * only recorded. Everything else is left where it is.
 */
export function aboutRevision(errors: Readonly<Record<string, readonly string[]>>, rows: readonly RevisionRow[], sends: boolean): Readonly<Record<string, readonly string[]>> {
  const asked = rows.filter((row) => !row.leftOut);
  const placed: Record<string, readonly string[]> = {};
  for (const [name, messages] of Object.entries(errors)) {
    const line = /^lines\[(\d+)\]/i.exec(name);
    const row = line === null ? undefined : asked[Number(line[1])];
    const place = line === null ? (name === 'body' && !sends ? 'note' : name) : row?.before ? `Item ${row.before.number}` : 'The added item';
    placed[place] = [...(placed[place] ?? []), ...(line === null ? messages : messages.map((message) => `${place}: ${message}`))];
  }
  return placed;
}

/**
 * The next version of a supplier's quotation: what is asked now. It starts from the latest version, and anything the supplier was asked can be changed: the message, the day to reply by, the
 * currency, the delivery terms, and the items. It goes to this supplier and, where they are ticked, to the others that were asked for the RFQ; or it is only recorded, when it was agreed in some other
 * way. The approved RFQ is not changed by it (docs/adr/0067).
 *
 * What goes to a supplier cannot be called back, so it is asked about first, as an enquiry is. Where the customer is named is told before anything is made, and the person says whether it goes as
 * it is.
 */
@Component({
  selector: 'erp-quotation-revision-dialog',
  imports: [ReactiveFormsModule, Checkbox, DatePicker, FormModal, FormSection, FormSpan, RadioGroup, RevisionItems, TextInput, Textarea],
  providers: [provideValidationMessages({ ...QUOTATION_MESSAGES, rfqNumber: (error) => `The subject must contain the RFQ number ${String(error)}, so that the answer can be found.` })],
  template: `
    <erp-form-modal [form]="form" [save]="save" [saveLabel]="saveLabel()">
      <div class="parts">
        <erp-radio-group label="What happens with it" formControlName="sending" [options]="choices" />

        <erp-form-section [heading]="sends() ? 'The mail' : 'What was agreed'">
          @if (sends()) {
            <erp-text-input label="Subject" formControlName="subject" autocomplete="off" [maxlength]="maxSubject" erpFormSpan="full" />
            <erp-textarea label="Message" formControlName="body" [rows]="9" [maxlength]="maxBody" counter erpFormSpan="full" />
          } @else {
            <erp-textarea
              label="Note"
              formControlName="note"
              [rows]="3"
              [maxlength]="maxBody"
              hint="Kept with the revision, for example how and with whom it was agreed. Nothing is sent to the supplier."
              erpFormSpan="full"
            />
          }
          <erp-date-picker label="Reply by" formControlName="replyBy" [hint]="sends() && !saysTheDay() ? 'The message does not say this day. Write it there too.' : undefined" />
          <erp-text-input label="Currency" formControlName="currency" maxlength="3" autocomplete="off" hint="Three letters, such as USD" />
          <erp-text-input label="Delivery terms" formControlName="deliveryTerms" [maxlength]="maxTerms" autocomplete="off" />
        </erp-form-section>

        <div class="part">
          <h3 class="heading">Items</h3>
          <erp-revision-items [within]="form" [rows]="rows()" [units]="units()" (rowsChange)="setRows($event)" />
        </div>

        @if (sends() && others.length > 0) {
          <div class="part" role="group" aria-labelledby="erp-revision-others">
            <h3 class="heading" id="erp-revision-others">Send the same changes to</h3>
            <p class="note">
              The other suppliers of {{ data.quotation.rfqNumber }}. Each gets a mail of its own that says only what this revision changes: its other items stay as it was asked for them, and an item you add
              is left out for a supplier that is asked for it already.
            </p>
            @for (other of others; track other.id) {
              <erp-checkbox [label]="other.label" [hint]="other.hint" [formControl]="other.ticked" />
            }
          </div>
        }
      </div>
    </erp-form-modal>
  `,
  styles: `
    .parts,
    .part {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    .parts {
      gap: var(--erp-space-6);
    }

    .heading {
      margin: 0;
      font-size: var(--erp-font-size-md);
      font-weight: var(--erp-font-weight-semibold);
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class QuotationRevisionDialog {
  private readonly api = inject(QuotationsApi);
  private readonly confirm = inject(ConfirmService);
  protected readonly data = injectModal<RevisionDialogData>().data;
  private readonly draft = this.data.draft;
  private readonly number = this.data.quotation.rfqNumber;

  protected readonly maxSubject = MAX_REVISION_SUBJECT;
  protected readonly maxBody = MAX_REVISION_BODY;
  protected readonly maxTerms = MAX_DELIVERY_TERMS;

  /** Sending it is offered unless this supplier cannot be written to, or the person may not; recording it, unless the person may not change quotations. Each says why, where it is. */
  protected readonly choices: readonly RadioOption<Sending>[] = [
    {
      value: 'send',
      label: `Send it to ${supplierOf(this.data.quotation) ?? 'the supplier'}`,
      description: this.draft.canSend
        ? 'A mail from the company\'s mailbox, with the sheet as Excel and PDF. What has changed is marked in it.'
        : (this.draft.cannotSendBecause ?? 'You may not send to suppliers. Ask somebody who may send enquiries.'),
      disabled: !this.draft.canSend,
    },
    {
      value: 'record',
      label: 'Only record it',
      description: this.data.mayRecord ? 'Nothing is sent: it was agreed in another way, or the supplier has other prices for the same items.' : 'You may not change supplier quotations.',
      disabled: !this.data.mayRecord,
    },
  ];

  private readonly ticks = new FormRecord<FormControl<boolean>>({});
  protected readonly others = this.draft.others.map((other) => {
    const ticked = new FormControl({ value: false, disabled: other.cannotSendBecause !== null }, { nonNullable: true });
    this.ticks.addControl(String(other.supplierId), ticked);
    return { id: other.supplierId, label: supplierLabel(other), hint: this.hintOf(other), ticked };
  });

  protected readonly form = new FormGroup({
    sending: new FormControl<Sending>(this.draft.canSend ? 'send' : 'record', { nonNullable: true }),
    subject: new FormControl(this.draft.subject, { nonNullable: true, validators: [requiredText, Validators.maxLength(MAX_REVISION_SUBJECT), this.holdsNumber()] }),
    body: new FormControl(this.draft.body, { nonNullable: true, validators: [requiredText, Validators.maxLength(MAX_REVISION_BODY)] }),
    note: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MAX_REVISION_BODY)] }),
    replyBy: new FormControl<string | null>(this.draft.replyBy),
    currency: new FormControl(this.draft.currency ?? '', { nonNullable: true, validators: [currencyCode] }),
    deliveryTerms: new FormControl(this.draft.deliveryTerms ?? '', { nonNullable: true, validators: [Validators.maxLength(MAX_DELIVERY_TERMS)] }),
    rows: new FormControl<readonly RevisionRow[]>(rowsOf(this.draft.lines), { nonNullable: true }),
    others: this.ticks,
  });

  protected readonly sends = toSignal(this.form.controls.sending.valueChanges.pipe(startWith(this.form.controls.sending.value), map((sending) => sending === 'send')), { requireSync: true });
  protected readonly rows = toSignal(this.form.controls.rows.valueChanges.pipe(startWith(this.form.controls.rows.value)), { requireSync: true });
  private readonly ticked = toSignal(this.ticks.valueChanges.pipe(startWith(null), map(() => this.tickedIds())), { requireSync: true });
  /** False when the message, in the person's own words, says nothing of the day in the field: the supplier would read one thing in the mail and another in the sheet. */
  protected readonly saysTheDay = toSignal(
    merge(this.form.controls.body.valueChanges, this.form.controls.replyBy.valueChanges).pipe(
      startWith(null),
      map(() => {
        const { body, replyBy } = this.form.controls;
        return replyBy.value === null || replyBy.invalid || [formatDate(replyBy.value, 'long'), formatDate(replyBy.value)].some((words) => body.value.includes(words));
      }),
    ),
    { requireSync: true },
  );
  protected readonly units = toSignal(inject(RfqsApi).units().pipe(catchError(() => of<readonly UnitChoice[]>([]))), { initialValue: [] });

  private readonly items = viewChild.required(RevisionItems);

  protected readonly saveLabel = computed(() => (!this.sends() ? 'Record the revision' : this.ticked().length === 0 ? 'Send the revision' : `Send to ${this.ticked().length + 1} suppliers`));

  constructor() {
    const { sending, subject, body, note, replyBy, currency } = this.form.controls;
    inCapitals(currency);

    // The day to reply by is said in the message too: while the message says it as it began, it follows the field. A day that is half typed is not one yet.
    let day = replyBy.value;
    replyBy.valueChanges.pipe(takeUntilDestroyed()).subscribe((now) => {
      if (replyBy.invalid) {
        return;
      }
      const message = withReplyBy(body.value, day, now);
      if (message !== body.value) {
        body.setValue(message);
      }
      day = now;
    });

    // Only the words that go with what was chosen are asked for: a mail has a subject and a message, a record may have a note.
    sending.valueChanges.pipe(startWith(sending.value), takeUntilDestroyed()).subscribe((chosen) => {
      for (const [control, on] of [[subject, chosen === 'send'], [body, chosen === 'send'], [note, chosen === 'record']] as const) {
        if (on) {
          control.enable({ emitEvent: false });
        } else {
          control.disable({ emitEvent: false });
        }
      }
      this.form.updateValueAndValidity({ emitEvent: false });
    });
  }

  private holdsNumber(): ValidatorFn {
    return (control) => {
      const words = String(control.value ?? '').trim();
      return words === '' || holdsRfqNumber(words, this.number) ? null : { rfqNumber: this.number };
    };
  }

  private hintOf(other: RevisionOther): string {
    if (other.cannotSendBecause !== null) {
      return other.cannotSendBecause;
    }
    return other.quotationNumber === null ? `${versionName(other.nextNumber)}. It has not answered yet.` : `${versionName(other.nextNumber)} of ${other.quotationNumber}.`;
  }

  private tickedIds(): readonly number[] {
    return Object.entries(this.ticks.controls).flatMap(([id, control]) => (control.enabled && control.value ? [Number(id)] : []));
  }

  protected setRows(rows: readonly RevisionRow[]): void {
    this.form.controls.rows.setValue(rows);
    this.form.controls.rows.markAsDirty();
  }

  /** Asks whether the revision goes, naming everybody it goes to. */
  private confirmSending(alsoSupplierIds: readonly number[]): Promise<boolean> {
    const names = [supplierOf(this.data.quotation) ?? 'the supplier', ...this.others.filter((other) => alsoSupplierIds.includes(other.id)).map((other) => other.label)];
    const each = names.length === 1 ? 'It goes out from the company\'s mailbox' : 'Each gets a mail of its own from the company\'s mailbox';
    return this.confirm.ask({
      title: names.length === 1 ? `Send ${versionName(this.draft.number)}?` : `Send the revision to ${names.length} suppliers?`,
      message: `${sentence(`The revision for ${this.number} will be emailed to ${joinNames(names)}`)} ${each}, at once, and it cannot be called back.`,
      confirmLabel: 'Send',
      cancelLabel: 'Not yet',
    });
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RevisionDialogResult>> => {
    // An item that is still open is meant too: it is part of this form, so nothing in it is wrong by now.
    this.items().takeOpen();
    const rows = this.form.controls.rows.value;

    const send = value.sending === 'send';
    if (!asksForSomething(rows)) {
      return { ok: false, message: 'Every item is left out. Put one back, or add what you ask for now.' };
    }

    const alsoSupplierIds = send ? this.tickedIds() : [];
    if (send && !(await this.confirmSending(alsoSupplierIds))) {
      return { ok: false, message: 'Nothing was made or sent. The revision is still here as you wrote it.' };
    }

    return this.make(
      {
        // The version the rows are from: a later one, made by somebody else meanwhile, is refused.
        after: this.draft.number - 1,
        send,
        subject: send ? value.subject.trim() : null,
        body: textOrNull(send ? value.body : value.note),
        replyBy: value.replyBy,
        currency: textOrNull(value.currency)?.toUpperCase() ?? null,
        deliveryTerms: textOrNull(value.deliveryTerms),
        lines: revisionLinesOf(rows),
        alsoSupplierIds,
        acknowledgeWarnings: false,
      },
      rows,
    );
  };

  private async make(input: AddRevisionInput, rows: readonly RevisionRow[]): Promise<FormSaveResult<RevisionDialogResult>> {
    try {
      const made = await firstValueFrom(this.api.addRevision(this.data.quotation.id, input));
      return { ok: true, value: { made, acknowledged: input.acknowledgeWarnings } };
    } catch (error) {
      const failure = ApiError.from(error);
      if (failure.code === NEEDS_ACKNOWLEDGEMENT && !input.acknowledgeWarnings) {
        const asItIs = await this.confirm.ask({
          title: 'Send it although it names the customer?',
          message: failure.message,
          confirmLabel: 'Send as it is',
          cancelLabel: 'Change the words',
          tone: 'danger',
        });
        return asItIs ? this.make({ ...input, acknowledgeWarnings: true }, rows) : { ok: false, message: 'Nothing was made or sent. Change the words that name the customer, then send it.' };
      }

      return Object.keys(failure.fieldErrors).length > 0
        ? { ok: false, fieldErrors: aboutRevision(failure.fieldErrors, rows, input.send) }
        : { ok: false, message: quotationRefusal(failure, true) };
    }
  }
}
