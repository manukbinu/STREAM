import { Component, ElementRef, Injector, afterNextRender, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, FormSubmittedEvent, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiError, FileDownloads } from '@erp/core';
import { saveRecord, textOrNull } from '@erp/core/records';
import {
  Alert,
  Button,
  ConfirmService,
  DatePicker,
  DescriptionItem,
  DescriptionList,
  FormGrid,
  FormModal,
  FormSpan,
  Lookup,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  RecordLink,
  Select,
  Skeleton,
  StatusBadge,
  Tab,
  TabContent,
  Tabs,
  TextInput,
  Textarea,
  UI_TEXT,
  applyServerErrors,
  focusFirstInvalid,
  injectRecordModal,
  provideValidationMessages,
  type FormSaveResult,
  type LookupSearch,
  type SelectOption,
} from '@erp/ui';
import { Subject, catchError, concat, filter, firstValueFrom, lastValueFrom, map, merge, of, switchMap, type Observable } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { sentence, supplierLabel } from '../record-parts/supplier-name';
import { NOT_TRIED_WORDS, mayHaveGone, nothingCanBeSent } from '../rfqs/rfq-enquiry-words';
import { QUOTATION_MESSAGES, answerRow, answersOf, type AnswerGroup, type AnswerRow, type AnswerTexts } from './quotation-answers';
import { QuotationAsked } from './quotation-asked';
import { QuotationChoices } from './quotation-choices';
import { QuotationFiles } from './quotation-files';
import { QuotationLines } from './quotation-lines';
import { QuotationMails } from './quotation-mails';
import {
  MAX_REMARKS,
  MAX_SUPPLIER_REFERENCE,
  latestVersion,
  moment,
  quotationStatus,
  supplierOf,
  versionName,
  versionOf,
  versionSending,
  type MadeRevision,
  type QuotationAnswerInput,
  type QuotationDetail,
  type QuotationDraft,
  type QuotationFile,
  type QuotationLine,
  type QuotationVersion,
} from './quotation-models';
import { QuotationRevisionDialog, type RevisionDialogData, type RevisionDialogResult } from './quotation-revision-dialog';
import { QuotationSending, type SendingRow } from './quotation-sending';
import { QuotationSupplierDialog, type QuotationSupplierDialogData } from './quotation-supplier-dialog';
import { QuotationVersionStanding } from './quotation-version';
import { isOutOfDate, quotationRefusal } from './quotation-words';
import { QuotationsApi } from './quotations-api';

/** What the window is doing for the person, while it does it: one thing at a time. */
type Acting = 'check' | 'supplier' | 'prices' | 'revision' | 'send' | 'remove' | 'sheet';

/** Where a new quotation stands once an RFQ and a supplier are chosen: what the supplier was asked is read before anything can be typed. */
type Draft =
  | { readonly kind: 'none' | 'loading' }
  | { readonly kind: 'failed'; readonly message: string }
  | { readonly kind: 'ready'; readonly draft: QuotationDraft };

type FormSaveRefusal = Extract<FormSaveResult, { readonly ok: false }>;

/** The answers that have a field in the table: what is wrong with one is said beside it. The rest are in the window of the item, so they are said above. */
const IN_THE_TABLE: ReadonlySet<string> = new Set(['unitPrice', 'currency', 'deliveryDays']);

/**
 * The words of the server about the items that were sent, put where the form finds them: "lines[2].unitPrice" is a field of the row that was sent third; what has no field in the table is a
 * sentence with the number of the item. What is about the files is said as it is.
 */
export function placeAnswers(errors: Readonly<Record<string, readonly string[]>>, sent: readonly AnswerRow[], rows: readonly AnswerRow[]): Readonly<Record<string, readonly string[]>> {
  const placed: Record<string, readonly string[]> = {};
  const add = (place: string, messages: readonly string[]): void => {
    placed[place] = [...(placed[place] ?? []), ...messages];
  };
  for (const [name, messages] of Object.entries(errors)) {
    const line = /^lines\[(\d+)\]\.(\w+)$/i.exec(name);
    const row = line === null ? undefined : sent[Number(line[1])];
    if (line === null || row === undefined) {
      add(/^fileIds/i.test(name) ? 'The files' : /^lines/i.test(name) ? 'The items' : name, messages);
    } else if (IN_THE_TABLE.has(line[2])) {
      add(`lines.${rows.indexOf(row)}.${line[2]}`, messages);
    } else {
      add(`Item ${row.line.number}`, messages.map((message) => `Item ${row.line.number}: ${message}`));
    }
  }
  return placed;
}

/**
 * A supplier's quotation for an RFQ, in the whole window (docs/adr/0067). It is in versions: the original enquiry and every revision after it, each with what was asked and what was answered; it
 * opens on the latest. What a supplier answers is put in here, or read from its mail, and stays as it is once there is a later version. The tabs beside it hold what was asked, the mails and the
 * files.
 *
 * The answers of the version that is shown are the form, and Save keeps them. Everything else is done at once and one at a time, and the window then shows what the server answered: marking it as
 * checked, saying which supplier it is from, taking the prices of a sheet that came by mail, and the revisions (made in a window of their own, sent, taken away). What was typed and not saved is
 * saved first. A quotation that is added starts from what its supplier was asked for the RFQ.
 */
@Component({
  selector: 'erp-quotation-form',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    DatePicker,
    DescriptionItem,
    DescriptionList,
    FormGrid,
    FormModal,
    FormSpan,
    Lookup,
    QuotationAsked,
    QuotationFiles,
    QuotationLines,
    QuotationMails,
    QuotationSending,
    QuotationVersionStanding,
    RecordLink,
    Select,
    Skeleton,
    StatusBadge,
    Tab,
    TabContent,
    Tabs,
    TextInput,
    Textarea,
  ],
  providers: [provideValidationMessages(QUOTATION_MESSAGES)],
  templateUrl: './quotation-form.html',
  styleUrl: './quotation-form.scss',
})
export class QuotationForm {
  private readonly api = inject(QuotationsApi);
  private readonly choices = inject(QuotationChoices);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly text = inject(UI_TEXT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly context = injectRecordModal<QuotationDetail, QuotationDetail>();

  /** The quotation as the server last said it. Null while a new one is being added. */
  protected readonly record = signal<QuotationDetail | null>(this.context.record);
  protected readonly viewing = this.context.mode === 'view';
  /** One whose supplier is not known opens on its mails: they are what says who it is from. */
  protected readonly tab = signal<string | null>(this.context.record !== null && this.context.record.supplierId === null ? 'mails' : 'quotation');

  protected readonly form = new FormGroup({
    rfqId: new FormControl<number | null>(null, { validators: [Validators.required] }),
    supplierId: new FormControl<number | null>(null, { validators: [Validators.required] }),
    supplierReference: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MAX_SUPPLIER_REFERENCE)] }),
    validUntil: new FormControl<string | null>(null),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MAX_REMARKS)] }),
    lines: new FormArray<AnswerGroup>([]),
    /** The files a person attached to the version that is shown. */
    files: new FormControl<readonly QuotationFile[]>([], { nonNullable: true }),
  });
  protected readonly maxReference = MAX_SUPPLIER_REFERENCE;
  protected readonly maxRemarks = MAX_REMARKS;

  private readonly formEvents = toSignal(this.form.events);
  /** The items of the version that is shown, each with the fields of its answers. */
  protected readonly rows = signal<readonly AnswerRow[]>([]);
  private readonly filesChanged = toSignal(this.form.controls.files.valueChanges);
  protected readonly files = computed(() => this.filesChanged() ?? this.form.controls.files.value);
  /** How many files the Files tab shows: those of every version, with the shown version's own as they are in the form. */
  protected readonly fileCount = computed(() => {
    const others = (this.record()?.files ?? []).filter((file) => file.kind !== 'person' || file.versionNumber !== this.shown()?.number);
    return others.length + this.files().length;
  });
  private readonly dirty = computed(() => {
    this.formEvents();
    return this.form.dirty;
  });
  protected readonly answersInvalid = computed(() => {
    this.formEvents();
    const { supplierReference, validUntil, remarks, lines } = this.form.controls;
    return [supplierReference, validUntil, remarks, lines].some((control) => control.touched && control.invalid);
  });

  // --- the version that is shown -------------------------------------------------------------------------------------------------------

  private readonly shownNumber = signal(this.context.record?.latestRevision ?? 0);
  protected readonly shown = computed<QuotationVersion | null>(() => {
    const quotation = this.record();
    return quotation === null ? null : versionOf(quotation, this.shownNumber());
  });
  /** The choice of a version is not a part of what is saved: a control of its own. */
  protected readonly versionChoice = new FormControl(this.shownNumber(), { nonNullable: true });
  protected readonly versionOptions = computed<readonly SelectOption<number>[]>(() =>
    [...(this.record()?.versions ?? [])].reverse().map((version) => ({ value: version.number, label: versionName(version.number), description: versionSending(version).label })),
  );

  // --- what the person may do ------------------------------------------------------------------------------------------------------------

  protected readonly mayEdit = computed(() => {
    const quotation = this.record();
    return quotation !== null && !quotation.isDeleted && this.permissions.can(OPERATIONS_PERMISSIONS.supplierQuotation.edit);
  });
  protected readonly toChoose = computed(() => this.record()?.supplierId === null);
  /** A revision can be made by whoever may send one, or keep a note of one. */
  protected readonly mayRevise = computed(() => {
    const quotation = this.record();
    return quotation !== null && !quotation.isDeleted && quotation.supplierId !== null && (quotation.canReviseAndSend || this.mayEdit());
  });
  protected readonly canCheck = computed(() => this.mayEdit() && this.record()?.status === 'new');
  /** The answers of the version that is shown can be typed. */
  protected readonly editable = computed(() => {
    const version = this.shown();
    return version === null ? this.draftReady() !== null : !this.viewing && this.mayEdit() && version.canAnswer;
  });
  /** Why they cannot, in a window that was opened for editing. */
  protected readonly notice = computed(() => {
    const quotation = this.record();
    const version = this.shown();
    if (quotation === null || version === null || this.viewing || this.editable() || this.toChoose()) {
      return null;
    }
    return quotation.isDeleted
      ? 'This quotation is deleted, so it cannot be changed.'
      : !this.mayEdit()
        ? 'You can look at this quotation. You may not change it.'
        : `${versionName(version.number)} already has prices, and there is a later version, so it stays as it is.`;
  });
  /** A link to another page can be followed without losing anything. (A window that is opened from the address closes with its page, without asking.) */
  protected readonly linked = computed(() => !this.dirty() && this.acting() === null);
  protected readonly rfqLinked = computed(() => this.linked() && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.view));

  // --- what it says ---------------------------------------------------------------------------------------------------------------------

  protected readonly status = computed(() => {
    const quotation = this.record();
    return quotation === null ? null : quotationStatus(quotation);
  });
  protected readonly supplier = computed(() => {
    const quotation = this.record();
    return quotation === null ? null : (supplierOf(quotation) ?? 'To be chosen');
  });
  protected readonly received = computed(() => {
    const at = this.record()?.receivedAt ?? null;
    return at === null ? 'Nothing yet' : moment(at);
  });
  protected readonly made = computed(() => {
    const quotation = this.record();
    return quotation === null ? null : `${moment(quotation.createdAt)}, ${quotation.createdByName === null ? 'from a mail' : `by ${quotation.createdByName}`}`;
  });
  protected readonly checked = computed(() => {
    const quotation = this.record();
    return quotation === null || quotation.checkedAt === null ? null : `${moment(quotation.checkedAt)}${quotation.checkedByName === null ? '' : `, by ${quotation.checkedByName}`}`;
  });
  /** Where the answers of the version are from, and who touched them last. */
  protected readonly answered = computed(() => {
    const version = this.shown();
    if (version === null || version.answeredAt === null) {
      return null;
    }
    const file = version.pricesFromFileId === null ? undefined : this.record()?.files.find((candidate) => candidate.id === version.pricesFromFileId);
    const who = version.answeredByName;
    const when = moment(version.answeredAt);
    if (file === undefined) {
      return `Put in${who === null ? '' : ` by ${who}`} on ${when}.`;
    }
    // A person had them read, or changed something after they were: which of the two is not kept, so it is not said.
    return who === null ? `The prices were read from ${file.fileName} on ${when}.` : `The prices were read from ${file.fileName}. Last changed by ${who} on ${when}.`;
  });
  /** The currency the supplier was asked to quote in. */
  protected readonly askedCurrency = computed(() => this.shown()?.currency ?? this.draftReady()?.currency ?? null);
  /** Which version's prices were read from which file. */
  protected readonly pricesOf = computed<ReadonlyMap<number, number>>(
    () => new Map((this.record()?.versions ?? []).flatMap((version) => (version.pricesFromFileId === null ? [] : [[version.pricesFromFileId, version.number] as const]))),
  );

  // --- a new one ------------------------------------------------------------------------------------------------------------------------

  protected readonly draft = signal<Draft>({ kind: 'none' });
  /** What the supplier was asked, once it has been read, and unless it has a quotation for the RFQ already. */
  protected readonly draftReady = computed(() => {
    const state = this.draft();
    return state.kind === 'ready' && state.draft.existingId === null ? state.draft : null;
  });
  protected readonly existing = computed(() => {
    const state = this.draft();
    return state.kind === 'ready' && state.draft.existingId !== null
      ? { id: state.draft.existingId, number: state.draft.existingNumber ?? 'the quotation', supplier: supplierLabel({ code: state.draft.supplierCode, name: state.draft.supplierName }), rfq: state.draft.rfqNumber }
      : null;
  });
  protected readonly draftFailure = computed(() => {
    const state = this.draft();
    return state.kind === 'failed' ? state.message : null;
  });
  /** The person asked for it again after it could not be read. */
  protected readonly draftAgain = new Subject<void>();
  private readonly rfqChosen = toSignal(this.form.controls.rfqId.valueChanges, { initialValue: null });
  protected readonly findRfqs = this.choices.findRfqs;
  protected readonly rfqById = this.choices.rfqById;
  /** Another RFQ is another search: the suppliers that were asked for it come first. */
  protected readonly findSuppliers = computed<LookupSearch<number>>(() => {
    const rfqId = this.rfqChosen() ?? undefined;
    return (term) => this.choices.findSuppliers(term, rfqId);
  });
  protected readonly supplierById = this.choices.supplierById;
  protected readonly upload = (file: File): Observable<QuotationFile> => this.api.upload(file);

  // --- what is being done -----------------------------------------------------------------------------------------------------------------

  protected readonly acting = signal<Acting | null>(null);
  /** What the last thing the person asked for was refused with, in words. */
  protected readonly problem = signal<readonly string[]>([]);
  /** How the revision that was made went to each supplier. */
  protected readonly sent = signal<readonly SendingRow[]>([]);
  protected readonly versionWorking = computed(() => {
    const acting = this.acting();
    return acting === 'send' || acting === 'remove' || acting === 'sheet' ? acting : null;
  });

  constructor() {
    const quotation = this.record();
    const { rfqId, supplierId } = this.form.controls;
    if (quotation !== null) {
      // What it is for and from is not a part of its answers.
      rfqId.disable({ emitEvent: false });
      supplierId.disable({ emitEvent: false });
      this.show(quotation, quotation.latestRevision);
    } else {
      supplierId.disable({ emitEvent: false });
      this.followChoices();
    }

    this.versionChoice.valueChanges.pipe(takeUntilDestroyed()).subscribe((number) => void this.look(number));

    // The first thing that is wrong is shown when Save is pressed, on the tab it is on.
    this.form.events
      .pipe(
        filter((event) => event instanceof FormSubmittedEvent),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        if (this.form.invalid) {
          this.revealWhatIsWrong();
        }
      });
  }

  // --- showing ----------------------------------------------------------------------------------------------------------------------------

  /** Makes one version of what the server says what the form holds. */
  private show(quotation: QuotationDetail, number: number): void {
    const version = versionOf(quotation, number);
    this.shownNumber.set(version.number);
    this.versionChoice.setValue(version.number, { emitEvent: false });
    this.putRows(version.lines, version.currency);
    this.form.patchValue({
      supplierReference: version.supplierReference ?? '',
      validUntil: version.validUntil,
      remarks: version.remarks ?? '',
      files: quotation.files.filter((file) => file.kind === 'person' && file.versionNumber === version.number),
    });
    this.form.markAsPristine();
    this.form.markAsUntouched();
  }

  private putRows(lines: readonly QuotationLine[], currency: string | null): void {
    const rows = lines.map((line) => answerRow(line, currency));
    this.rows.set(rows);
    this.form.setControl('lines', new FormArray(rows.map((row) => row.answers)));
  }

  /** What the server answered is what the window shows from now on: the version that was shown, or the one that is named. */
  private adopt(quotation: QuotationDetail, number = this.shownNumber()): void {
    this.record.set(quotation);
    this.show(quotation, number);
  }

  /** Another version is asked for. What was typed for this one and not saved would be lost, so that is asked about first. */
  private async look(number: number): Promise<void> {
    const quotation = this.record();
    if (quotation === null || number === this.shownNumber()) {
      return;
    }

    if (this.form.dirty) {
      const leave = await this.confirm.ask({
        title: this.text.discardTitle,
        message: `What you changed in ${versionName(this.shownNumber())} is not saved. It is lost when you look at another version.`,
        confirmLabel: this.text.discard,
        cancelLabel: this.text.keepEditing,
        tone: 'danger',
      });
      if (!leave) {
        this.versionChoice.setValue(this.shownNumber(), { emitEvent: false });
        return;
      }
    }

    this.show(quotation, number);
  }

  private revealWhatIsWrong(): void {
    this.tab.set('quotation');
    afterNextRender(() => void focusFirstInvalid(this.host.nativeElement), { injector: this.injector });
  }

  // --- a new one ------------------------------------------------------------------------------------------------------------------------

  /** An RFQ and a supplier are chosen, one after the other, and what the supplier was asked is read. */
  private followChoices(): void {
    const { rfqId, supplierId } = this.form.controls;
    rfqId.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => {
      // Another RFQ was asked of other suppliers.
      supplierId.setValue(null);
      if (id === null) {
        supplierId.disable();
      } else {
        supplierId.enable();
      }
    });

    merge(rfqId.valueChanges, supplierId.valueChanges, this.draftAgain)
      .pipe(
        switchMap(() => {
          const [rfq, supplier] = [rfqId.value, supplierId.value];
          return rfq === null || supplier === null
            ? of<Draft>({ kind: 'none' })
            : concat(
                of<Draft>({ kind: 'loading' }),
                this.api.draft(rfq, supplier).pipe(
                  map((draft): Draft => ({ kind: 'ready', draft })),
                  catchError((error: unknown) => of<Draft>({ kind: 'failed', message: ApiError.from(error).message })),
                ),
              );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.startFrom(state));
  }

  /** The RFQ whose items are in the table. */
  private itemsOf: number | null = null;

  private startFrom(state: Draft): void {
    this.draft.set(state);
    if (state.kind !== 'ready') {
      return;
    }

    const { draft } = state;
    if (draft.existingId !== null) {
      applyServerErrors(this.form, { supplierId: [`This supplier already has ${draft.existingNumber ?? 'a quotation'} for ${draft.rfqNumber}.`] });
      // Nothing is lost by going to that one, unless something was typed before.
      this.form.controls.rfqId.markAsPristine();
      this.form.controls.supplierId.markAsPristine();
      return;
    }

    // What was typed stays with its item when only the supplier was the wrong one.
    const typed = new Map<number | null, AnswerTexts>(
      this.itemsOf === draft.rfqId ? this.rows().filter((row) => row.answers.dirty).map((row) => [row.line.rfqLineId, row.answers.getRawValue()]) : [],
    );
    this.itemsOf = draft.rfqId;
    this.putRows(draft.lines, draft.currency);
    for (const row of this.rows()) {
      const texts = typed.get(row.line.rfqLineId);
      if (texts !== undefined) {
        row.answers.setValue(texts);
        row.answers.markAsDirty();
      }
    }
  }

  // --- saving ---------------------------------------------------------------------------------------------------------------------------

  protected setFiles(files: readonly QuotationFile[]): void {
    this.form.controls.files.setValue(files);
    this.form.controls.files.markAsDirty();
  }

  /** Sends the answers: a new quotation, or what was changed in the version that is shown. An item nobody touched is left out, and stays as it is. */
  private async persist(): Promise<FormSaveResult<QuotationDetail>> {
    const value = this.form.getRawValue();
    const said = { supplierReference: textOrNull(value.supplierReference), validUntil: value.validUntil, remarks: textOrNull(value.remarks) };
    const record = this.record();
    const version = this.shown();
    const changed = this.rows().filter((row) => row.answers.dirty);
    const answers = (row: AnswerRow): QuotationAnswerInput => (record === null ? { rfqLineId: row.line.rfqLineId, ...answersOf(row.answers) } : { number: row.line.number, ...answersOf(row.answers) });
    const saved = await saveRecord(
      record === null || version === null
        ? this.api.create({ ...said, rfqId: value.rfqId as number, supplierId: value.supplierId as number, lines: changed.map(answers), fileIds: value.files.map((file) => file.id) })
        : this.api.saveAnswers(record.id, {
            ...said,
            versionNumber: version.number,
            rowVersion: version.rowVersion,
            lines: changed.length === 0 ? null : changed.map(answers),
            fileIds: this.form.controls.files.dirty ? value.files.map((file) => file.id) : null,
          }),
    );
    return saved.ok || saved.fieldErrors === undefined ? saved : { ...saved, fieldErrors: placeAnswers(saved.fieldErrors, changed, this.rows()) };
  }

  protected readonly save = async (): Promise<FormSaveResult<QuotationDetail>> => {
    const record = this.record();
    if (record === null) {
      const existing = this.existing();
      if (existing !== null) {
        return { ok: false, message: `${existing.supplier} already has ${existing.number} for ${existing.rfq}. Open it to put in what the supplier says now.` };
      }
      if (this.draftReady() === null) {
        return {
          ok: false,
          message: this.draft().kind === 'failed' ? 'What the supplier was asked could not be read, so there is nothing to save yet. Try again.' : 'Wait until the items the supplier was asked about are shown, then save.',
        };
      }
    } else if (!this.form.dirty || !this.editable()) {
      // Nothing was changed, or nothing can be: there is nothing to send, and Save closes the window as it always does.
      return { ok: true, value: record };
    }

    const saved = await this.persist();
    if (saved.ok) {
      this.notifications.success(`${(saved.value as QuotationDetail).number} ${record === null ? 'added' : 'saved'}.`);
    }
    return saved;
  };

  /** Keeps what was typed before something else is done. False when it could not be: what is wrong is shown, or what the server refused is said. */
  private async saveUnsaved(): Promise<boolean> {
    if (!this.form.dirty) {
      return true;
    }

    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.revealWhatIsWrong();
      return false;
    }

    const saved = await this.persist();
    if (!saved.ok) {
      this.showRefusal(saved);
      return false;
    }

    const quotation = saved.value as QuotationDetail;
    this.adopt(quotation);
    this.context.modal.notifySaved(quotation);
    return true;
  }

  private showRefusal(result: FormSaveRefusal): void {
    const unplaced = applyServerErrors(this.form, result.fieldErrors);
    this.problem.set([...(result.message ? [result.message] : []), ...unplaced]);
    if (this.form.invalid) {
      this.revealWhatIsWrong();
    }
  }

  // --- what the buttons do ---------------------------------------------------------------------------------------------------------------

  /**
   * Does one thing to the quotation, with the window busy (it cannot be closed meanwhile): what was typed is saved first, what the server answers is what the window shows, the list is told, and
   * the person is told what was done. What is refused is said in words, and a quotation that has moved on is read again.
   */
  private async perform(action: Acting, run: (quotation: QuotationDetail) => Promise<QuotationDetail>, done: string, number?: (quotation: QuotationDetail) => number): Promise<void> {
    await this.exclusively(action, async () => {
      if (await this.saveUnsaved()) {
        const quotation = await run(this.record() as QuotationDetail);
        this.adopt(quotation, number?.(quotation));
        this.context.modal.notifySaved(quotation);
        this.notifications.success(done);
      }
    });
  }

  /** Runs one thing with the window busy, and gives back what it came to: nothing when something else is being done already, or when it was refused, which is then said. */
  private async exclusively<T>(action: Acting, run: () => Promise<T>): Promise<T | undefined> {
    if (this.acting() !== null) {
      return undefined;
    }

    this.acting.set(action);
    this.context.modal.setBusy(true);
    this.problem.set([]);
    try {
      return await run();
    } catch (error) {
      await this.refuse(ApiError.from(error));
      return undefined;
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
    }
  }

  private async refuse(failure: ApiError): Promise<void> {
    const unsaved = this.form.dirty;
    this.problem.set([quotationRefusal(failure, unsaved)]);
    if (isOutOfDate(failure) && !unsaved) {
      await this.readAgain();
    }
  }

  /** Shows the quotation as the server says it is now. */
  private async readAgain(): Promise<void> {
    const quotation = this.record();
    if (quotation === null) {
      return;
    }

    try {
      const fresh = await firstValueFrom(this.api.get(quotation.id));
      this.adopt(fresh);
      this.context.modal.notifySaved(fresh);
    } catch {
      // What was said is true all the same; it is read again the next time it is opened.
    }
  }

  protected check(): Promise<void> {
    return this.perform('check', (quotation) => firstValueFrom(this.api.check(quotation.id)), 'Marked as checked.');
  }

  /** Says which supplier a quotation is from. When that one has a quotation already, the mails have moved there, and that is the one to look at. */
  protected async chooseSupplier(): Promise<void> {
    const quotation = this.record();
    if (quotation === null || this.acting() !== null) {
      return;
    }

    const dialog = this.modals.open<QuotationSupplierDialog, QuotationDetail, QuotationSupplierDialogData>(QuotationSupplierDialog, {
      title: `Supplier of ${quotation.number}`,
      mode: 'edit',
      size: 'md',
      data: { quotationId: quotation.id, rfqId: quotation.rfqId, rfqNumber: quotation.rfqNumber },
    });
    const chosen = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (chosen === undefined || chosen === null) {
      return;
    }

    this.context.modal.notifySaved(chosen);
    if (chosen.id === quotation.id) {
      this.adopt(chosen, chosen.latestRevision);
      this.tab.set('quotation');
      this.notifications.success(sentence(`${chosen.number} is from ${supplierOf(chosen) ?? 'the supplier'}`));
      return;
    }

    this.notifications.success(`${sentence(`The mails are in ${chosen.number} now, the quotation of ${supplierOf(chosen) ?? 'that supplier'}`)} ${quotation.number} is gone.`);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { view: chosen.id, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  // --- files ------------------------------------------------------------------------------------------------------------------------------

  protected async download(file: QuotationFile): Promise<void> {
    const quotation = this.record();
    if (quotation === null) {
      return;
    }

    try {
      await this.downloads.save(this.api.fileUrl(quotation.id, file.id), file.fileName);
    } catch (error) {
      this.problem.set([`${file.fileName} could not be downloaded: ${ApiError.from(error).message}`]);
    }
  }

  /** Puts the prices of a sheet that came by mail into the version it was made for. Prices that are there already, saved or just typed, are only replaced after a yes. */
  protected async usePrices(file: QuotationFile): Promise<void> {
    const quotation = this.record();
    if (quotation === null || file.fillsVersion === null || this.acting() !== null) {
      return;
    }

    const into = file.fillsVersion;
    const name = versionName(into);
    const typed = this.shownNumber() === into && this.rows().some((row) => row.answers.dirty && row.priced().price !== null);
    if (typed || versionOf(quotation, into).lines.some((line) => line.unitPrice !== null)) {
      const replace = await this.confirm.ask({
        title: `Replace the prices of ${name}?`,
        message: `${name} has prices already. What "${file.fileName}" says takes their place, for every item it answers.`,
        confirmLabel: 'Use these prices',
      });
      if (!replace) {
        return;
      }
    }

    await this.takePrices(file, into, false, `The prices are in ${name}.`, () => into);
  }

  /** Keeps the prices of a sheet as a version of their own, when the supplier sent new ones unasked. */
  protected async recordRevision(file: QuotationFile): Promise<void> {
    const quotation = this.record();
    if (quotation === null || file.fillsVersion === null || this.acting() !== null) {
      return;
    }

    const next = versionName(quotation.latestRevision + 1);
    const record = await this.confirm.ask({
      title: `Record these prices as ${next}?`,
      message: `${versionName(quotation.latestRevision)} stays as it is, and ${next} has the prices of "${file.fileName}". Nothing is sent to the supplier.`,
      confirmLabel: `Record ${next}`,
    });
    if (!record) {
      return;
    }

    await this.takePrices(file, file.fillsVersion, true, `Recorded as ${next}.`, (fresh) => fresh.latestRevision);
  }

  /**
   * Has the server take the prices of a file, against the version of the answers the person was shown: what somebody else put in meanwhile is not written over. They are looked at then, unless
   * something went wrong, which is said where the person is.
   */
  private async takePrices(file: QuotationFile, into: number, asNewRevision: boolean, done: string, number: (quotation: QuotationDetail) => number): Promise<void> {
    await this.perform('prices', (held) => firstValueFrom(this.api.usePrices(held.id, file.id, { asNewRevision, rowVersion: versionOf(held, into).rowVersion })), done, number);
    if (this.problem().length === 0) {
      this.tab.set('quotation');
    }
  }

  // --- versions ---------------------------------------------------------------------------------------------------------------------------

  /** The sheet of the version that is shown: once it was sent, the very file that was sent. */
  protected async sheet(format: 'xlsx' | 'pdf'): Promise<void> {
    const quotation = this.record();
    const version = this.shown();
    if (quotation === null || version === null || this.acting() !== null) {
      return;
    }

    this.acting.set('sheet');
    this.problem.set([]);
    try {
      const name = await this.downloads.download(this.api.sheetUrl(quotation.id, version.number), `${quotation.rfqNumber} ${versionName(version.number)}.${format}`, { format });
      this.notifications.success(`The sheet was saved as ${name}.`);
    } catch (error) {
      this.problem.set([quotationRefusal(ApiError.from(error))]);
    } finally {
      this.acting.set(null);
    }
  }

  /** Makes the next revision, in a window of its own that starts from the latest version, and sends what is to be sent. */
  protected async revise(): Promise<void> {
    const data = await this.exclusively('revision', async (): Promise<RevisionDialogData | undefined> => {
      if (!(await this.saveUnsaved())) {
        return undefined;
      }

      const quotation = this.record() as QuotationDetail;
      const draft = await firstValueFrom(this.api.revisionDraft(quotation.id));
      if (!draft.canSend && !this.mayEdit()) {
        this.problem.set([draft.cannotSendBecause ?? 'You may not send to suppliers. Ask somebody who may send enquiries.']);
        return undefined;
      }
      return { quotation, draft, mayRecord: this.mayEdit() };
    });
    if (data === undefined) {
      return;
    }

    const dialog = this.modals.open<QuotationRevisionDialog, RevisionDialogResult, RevisionDialogData>(QuotationRevisionDialog, {
      title: `${versionName(data.draft.number)} of ${data.quotation.number}`,
      mode: 'create',
      size: 'xl',
      data,
    });
    const result = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (result === undefined || result === null) {
      return;
    }

    const { made, quotation } = result.made;
    this.adopt(quotation, quotation.latestRevision);
    this.context.modal.notifySaved(quotation);
    const waiting = made.filter((one) => one.toBeSent);
    if (waiting.length === 0) {
      this.notifications.success(`${versionName(quotation.latestRevision)} recorded.`);
    } else {
      await this.sendAll(waiting, result.acknowledged);
    }
  }

  /**
   * Sends the revisions that were just made, one supplier after another: each is a mail of its own, so what goes wrong with one does not stop the rest, unless the company's mailbox cannot send at
   * all. One that did not go waits in its own quotation, and can be sent from there. How each went is only told line by line when there is more than one.
   */
  private async sendAll(waiting: readonly MadeRevision[], acknowledged: boolean): Promise<void> {
    const before = this.record() as QuotationDetail;
    this.sent.set(
      waiting.map((one) => ({ quotationId: one.quotationId, quotationNumber: one.quotationNumber, supplier: supplierLabel({ code: one.supplierCode, name: one.supplierName }), version: versionName(one.number), state: 'waiting', text: null })),
    );
    await this.exclusively('send', async () => {
      let stopped = false;
      for (const one of waiting) {
        if (stopped) {
          this.mark(one.quotationId, 'skipped', NOT_TRIED_WORDS);
          continue;
        }

        this.mark(one.quotationId, 'sending', null);
        try {
          const fresh = await firstValueFrom(this.api.sendRevision(one.quotationId, one.number, acknowledged));
          this.mark(one.quotationId, 'sent', null);
          if (one.quotationId === before.id) {
            this.adopt(fresh);
            this.context.modal.notifySaved(fresh);
          }
        } catch (error) {
          const failure = ApiError.from(error);
          stopped = nothingCanBeSent(failure);
          this.mark(one.quotationId, mayHaveGone(failure) ? 'unknown' : 'failed', quotationRefusal(failure));
        }
      }
      const own = this.sent().find((row) => row.quotationId === before.id);
      if (own !== undefined && own.state !== 'sent') {
        await this.notSent(before, this.sent().length === 1 ? own.text : null);
      }
    });

    const rows = this.sent();
    const all = rows.every((row) => row.state === 'sent');
    if (all) {
      this.notifications.success(rows.length === 1 ? sentence(`${rows[0].version} sent to ${rows[0].supplier}`) : `The revision went to ${rows.length} suppliers.`);
    }
    if (all || rows.length === 1) {
      this.sent.set([]);
    }
  }

  /**
   * A revision did not go, or nobody knows yet whether it did. When the mail service would not take the mail, why is kept with the version and said there as soon as the quotation is read again;
   * anything else (`text`) is said above.
   */
  private async notSent(before: QuotationDetail, text: string | null): Promise<void> {
    const { attempts } = versionOf(before, this.shownNumber());
    await this.readAgain();
    const now = this.shown();
    const saidThere = now !== null && now.attempts > attempts && now.lastError !== null;
    if (text !== null && !saidThere) {
      this.problem.set([text]);
    }
  }

  private mark(quotationId: number, state: SendingRow['state'], text: string | null): void {
    this.sent.update((rows) => rows.map((row) => (row.quotationId === quotationId ? { ...row, state, text } : row)));
  }

  /** Sends a revision that waits, or sends one again that failed or came back. */
  protected async send(): Promise<void> {
    const quotation = this.record();
    const version = this.shown();
    if (quotation === null || version === null || this.acting() !== null) {
      return;
    }

    const name = versionName(version.number);
    const names = version.warnings.map((warning) => warning.message).join(' ');
    const yes = await this.confirm.ask({
      title: `Send ${name} to ${supplierOf(quotation) ?? 'the supplier'}?`,
      message: `It goes out from the company's mailbox, with the sheet as Excel and PDF.${version.sending === 'sending' ? ' If it has gone already, it does not go a second time.' : ''}${names === '' ? '' : ` It names the customer: ${names}`}`,
      confirmLabel: names === '' ? 'Send' : 'Send as it is',
      tone: names === '' ? 'default' : 'danger',
    });
    if (!yes) {
      return;
    }

    this.sent.set([]);
    await this.exclusively('send', async () => {
      if (!(await this.saveUnsaved())) {
        return;
      }

      try {
        const fresh = await firstValueFrom(this.api.sendRevision(quotation.id, version.number, names !== ''));
        this.adopt(fresh);
        this.context.modal.notifySaved(fresh);
        this.notifications.success(`${name} sent.`);
      } catch (error) {
        await this.notSent(quotation, quotationRefusal(ApiError.from(error)));
      }
    });
  }

  /** Takes away the latest revision, while it has gone nowhere. A quotation that was only made to hold it goes with it, and the window closes. */
  protected async remove(): Promise<void> {
    const quotation = this.record();
    const version = this.shown();
    if (quotation === null || version === null || this.acting() !== null) {
      return;
    }

    const name = versionName(version.number);
    const sure = await this.confirm.ask({
      title: `Remove ${name}?`,
      message: 'It has not been sent, and nothing has come back for it. What it asks for is lost.',
      confirmLabel: 'Remove',
      tone: 'danger',
    });
    if (!sure) {
      return;
    }

    const removed = await this.exclusively('remove', () => firstValueFrom(this.api.removeRevision(quotation.id, version.number)));
    if (removed === undefined) {
      return;
    }

    this.context.modal.notifySaved(removed.quotation ?? quotation);
    if (removed.quotation === null) {
      this.notifications.success(`${name} is removed, and ${quotation.number} with it: it was only made to hold the revision.`);
      this.context.modal.close();
    } else {
      this.adopt(removed.quotation, latestVersion(removed.quotation).number);
      this.notifications.success(`${name} is removed.`);
    }
  }
}
