import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  FormControl,
  FormGroup,
  FormSubmittedEvent,
  ReactiveFormsModule,
  Validators,
  type AbstractControl,
  type ValidationErrors,
  type ValidatorFn,
} from '@angular/forms';
import { ApiError } from '@erp/core';
import { saveRecord, textOrNull, trimmed } from '@erp/core/records';
import {
  Alert,
  Button,
  ConfirmService,
  DatePicker,
  DescriptionItem,
  DescriptionList,
  ExportMenu,
  FormActions,
  FormGrid,
  FormModal,
  FormSpan,
  ModalFooter,
  NotificationService,
  PERMISSION_CHECKER,
  Select,
  StatusBadge,
  Tab,
  TabContent,
  Tabs,
  TextInput,
  Textarea,
  applyServerErrors,
  focusFirstInvalid,
  injectRecordModal,
  provideValidationMessages,
  type FormSaveResult,
  type SelectOption,
} from '@erp/ui';
import { catchError, filter, firstValueFrom, map, of } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { DocumentTypeChoice } from '../record-parts/record-rows';
import { RfqAdditionalDocuments } from './rfq-additional-documents';
import { OUT_OF_DATE, approvalNote, instant, refusalWords } from './rfq-approval';
import { RfqBidderIcv } from './rfq-bidder-icv';
import {
  BID_VALIDATION_MESSAGES,
  EMPTY_BID,
  EMPTY_PRINCIPAL,
  bidFormValueOf,
  bidInputOf,
  principalFormValueOf,
  principalInputOf,
  validDays,
  validPercent,
  type AdditionalDocumentKind,
  type BiddingAs,
  type IcvType,
  type PrincipalStructure,
  type RfqBid,
  type RfqBidAdditionalDocument,
  type RfqBidDocument,
  type RfqBidDocumentKind,
  type RfqPrincipal,
  type RfqPrincipalDocument,
  type YesPartialNo,
} from './rfq-bid-models';
import { RfqFiles } from './rfq-files';
import { RfqImportPanel } from './rfq-import-panel';
import type { RfqEnquiryPlan } from './rfq-enquiry-models';
import { RfqLines } from './rfq-lines';
import { RfqNewItems, type NewItemsOutcome } from './rfq-new-items';
import { RfqPrincipalDocuments, type PrincipalStatus } from './rfq-principal-documents';
import { RfqSuppliers, type RfqIdentity } from './rfq-suppliers';
import { RfqTechnicalDetails } from './rfq-technical-details';
import { canChange, lineInputOf, lineRowOf, rfqStatus, type CustomerChoice, type RfqTypeChoice, type RfqDetail, type RfqFile, type RfqInput, type RfqLineRow } from './rfq-models';
import { RfqsApi } from './rfqs-api';

/** The fields of the first tab, for marking it when one of them is wrong. */
const DETAIL_FIELDS = ['customerId', 'rfqTypeId', 'customerRfqNumber', 'rfqDate', 'title', 'buyerName', 'buyerEmail', 'currency', 'incoterm', 'incotermPlace', 'shipTo', 'remarks'] as const;

/** The fields of the tabs of the bid, for marking a tab when one of them is wrong. */
const TECHNICAL_FIELDS = ['biddingAs', 'hasTechnicalDeviation', 'bidValidityDays', 'specialInstructions'] as const;
const ICV_FIELDS = ['bidderIcvType', 'bidderIcvScore', 'icvCertificateExpiry', 'isLocalManufacturer', 'prequalification', 'localSourcing'] as const;
const PRINCIPAL_FIELDS = ['icvType', 'structure', 'icvScore'] as const;

/** Where the bid's tabs and the principal's are, for the footer of a window whose RFQ cannot be changed: Save bid details is the filled button while one of them is shown. */
const BID_TABS: readonly string[] = ['technical', 'icv', 'principal'];

/** Three letters, whatever their case: the server keeps them in capitals. */
const currencyCode: ValidatorFn = (control): ValidationErrors | null => {
  const text = typeof control.value === 'string' ? control.value.trim() : '';
  return text === '' || /^[A-Za-z]{3}$/.test(text) ? null : { currency: true };
};

/** A save that was refused. */
type FormSaveRefusal = Extract<FormSaveResult, { readonly ok: false }>;

/** Why an RFQ cannot be changed, in the words of where it stands. */
export function whyNotChangeable(rfq: Pick<RfqDetail, 'status' | 'isDeleted'>): string {
  if (rfq.isDeleted) {
    return 'This RFQ is deleted, so it cannot be changed.';
  }
  switch (rfq.status) {
    case 'submitted':
      return 'This RFQ is waiting for approval, so it cannot be changed.';
    case 'approved':
      return 'This RFQ is approved, so it cannot be changed.';
    case 'sent':
      return 'This RFQ has been sent to the suppliers, so it cannot be changed.';
    default:
      return 'This RFQ cannot be changed now.';
  }
}

/**
 * What the server says about the lines and the files has no field to stand beside, and a line is told by its place: "lines[2].quantity" is
 * "Line 3: The quantity must be greater than zero." Each is a sentence of its own in the alert above the form (a name that no field has is
 * how the form modal knows to put it there), and what is about a field is left where it is.
 */
export function sayAboutLines(result: FormSaveRefusal): { readonly result: FormSaveRefusal; readonly aboutLines: boolean } {
  if (result.fieldErrors === undefined) {
    return { result, aboutLines: false };
  }

  const rest: Record<string, readonly string[]> = {};
  const add = (place: string, messages: readonly string[]): void => {
    rest[place] = [...(rest[place] ?? []), ...messages];
  };
  let aboutLines = false;
  for (const [name, messages] of Object.entries(result.fieldErrors)) {
    const line = /^lines(?:\[(\d+)\])?(?:[.[]|$)/i.exec(name);
    if (line !== null) {
      aboutLines = true;
      const place = line[1] === undefined ? 'The lines' : `Line ${Number(line[1]) + 1}`;
      add(place, messages.map((message) => (line[1] === undefined ? message : `${place}: ${message}`)));
    } else if (/^fileIds/i.test(name)) {
      add('The files', messages);
    } else {
      add(name, messages);
    }
  }
  return { result: { ok: false, message: result.message, fieldErrors: rest }, aboutLines };
}

/**
 * What the server says about a part of the bid, put where the window can place it: a field of the part is named by its path (`bid.bidValidityDays`), so that the form finds the
 * control in its group; what is about the documents as a whole has no field to stand beside, and is a sentence of its own in the alert above the tabs.
 */
export function placeOnPart(result: FormSaveRefusal, part: 'bid' | 'principal'): FormSaveRefusal {
  if (result.fieldErrors === undefined) {
    return result;
  }

  const placed: Record<string, readonly string[]> = {};
  const add = (place: string, messages: readonly string[]): void => {
    placed[place] = [...(placed[place] ?? []), ...messages];
  };
  for (const [name, messages] of Object.entries(result.fieldErrors)) {
    if (/^(documentIds?|documents|additionalDocuments)(?:[.[]|$)/i.test(name)) {
      add(part === 'bid' ? 'The documents' : 'The principal documents', messages);
    } else {
      add(`${part}.${name}`, messages);
    }
  }
  return { ok: false, message: result.message, fieldErrors: placed };
}

/** What was kept when a later part of a save is refused: said first, so that nobody saves the same RFQ twice or wonders what happened to what they typed. */
function keptWords(rfq: boolean, bid: boolean): string | null {
  if (rfq && bid) {
    return 'The RFQ and its bid details were saved';
  }
  if (rfq) {
    return 'The RFQ was saved';
  }
  return bid ? 'The bid details were saved' : null;
}

/**
 * An RFQ, in the whole window: its details on the first tab, the lines the customer asked for on the second, their files on the third, and the company's answers to the
 * customer's bid sheet on the next: the technical details, the bidder ICV and (for a person who may see them) the principal documents (docs/adr/0059). It is added, changed while
 * it is a draft or has been returned, and only looked at once it is waiting for approval, approved or sent; a sentence says why. A supplier is shown by its ID and by nothing else,
 * anywhere in it.
 *
 * The lines and the files are kept whole by the form and sent whole with the RFQ: a row or a file that is left out is removed by the server.
 *
 * **The bid is the one part that can be changed in every status** (of an RFQ that is not deleted): the answers are typed after the RFQ was imported, and the principal's quotation
 * only exists after the enquiries went out. It is saved through addresses of its own, so that saving it does not touch the RFQ, whose version the Suppliers tab saves against.
 * One Save does what changed, one part after another, and stops at the first the server refuses; what was kept before that is said, and the window shows it (a new RFQ that was
 * made becomes the RFQ the window is about, so that the next Save changes it and does not make another). In the window of an RFQ that cannot be changed the footer has Save bid
 * details, which does the same for the bid alone and leaves the window open.
 *
 * What the window says it holds is what the server last said (`record`): what it opened with, and then each answer to what the person did in it. That is
 * how it can stay open while an RFQ is submitted, approved or returned, and show where it stands afterwards. What was typed in the bid and not saved is the person's: asking the
 * server again (after an approval, an enquiry that was sent) does not take it away. The window's own buttons are
 *
 *  - **Submit for approval**, for a draft or a returned RFQ the person may change. Changes that were not saved are saved first, and what is sent is the
 *    version that save answered with. What is missing is the server's to say (`submitProblems`): the button waits while the list is not empty, unless
 *    there are changes not saved, which may be what puts it right.
 *  - **Approve** and **Return** (with the reason, asked in words), for an RFQ that is waiting, to a person in the role that approves it. The server says
 *    who that is (`canApprove`); nothing here works it out.
 *
 * Save stays the one filled action; these are raised beside it.
 */
@Component({
  selector: 'erp-rfq-form',
  imports: [
    NgTemplateOutlet,
    ReactiveFormsModule,
    Alert,
    Button,
    DatePicker,
    DescriptionItem,
    DescriptionList,
    ExportMenu,
    FormActions,
    FormGrid,
    FormModal,
    FormSpan,
    ModalFooter,
    RfqAdditionalDocuments,
    RfqBidderIcv,
    RfqFiles,
    RfqImportPanel,
    RfqLines,
    RfqPrincipalDocuments,
    RfqSuppliers,
    RfqTechnicalDetails,
    Select,
    StatusBadge,
    Tab,
    TabContent,
    Tabs,
    TextInput,
    Textarea,
  ],
  providers: [provideValidationMessages({ currency: () => 'A currency is three letters, such as USD.', ...BID_VALIDATION_MESSAGES })],
  templateUrl: './rfq-form.html',
  styleUrl: './rfq-form.scss',
})
export class RfqForm {
  private readonly api = inject(RfqsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly newItems = inject(RfqNewItems);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly context = injectRecordModal<RfqDetail, RfqDetail>();
  /** The window is still open: the Item windows are not opened for one that has gone. */
  private here = true;

  /** The RFQ as the server last said it. Null while a new one is being made. */
  protected readonly record = signal<RfqDetail | null>(this.context.record);
  protected readonly viewing = this.context.mode === 'view';
  /** The RFQ is new, or a draft or a returned one: the only ones that can be changed. */
  protected readonly changeable = computed(() => {
    const rfq = this.record();
    return rfq === null || canChange(rfq);
  });
  /** What can be typed into: not a view, and not an RFQ that is waiting, approved, sent or deleted. */
  protected readonly editable = computed(() => !this.viewing && this.changeable());
  /** It was asked for editing and cannot be changed: it is shown with every field switched off, and nothing to save. */
  protected readonly reading = computed(() => !this.viewing && !this.changeable());
  /** Why it cannot be changed, when it cannot. */
  protected readonly notice = computed(() => {
    const rfq = this.record();
    return rfq === null || this.changeable() ? null : whyNotChangeable(rfq);
  });
  protected readonly canEdit = computed(() => this.changeable() && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit));
  /**
   * Whether a person looking at the RFQ is offered to open it for changing: any RFQ that is not deleted, for a person who may edit RFQs, because the bid can be changed in every
   * status. (What it lets them change in one that cannot be changed is said by the notice above the tabs.)
   */
  protected readonly canOpenForEditing = computed(() => this.record()?.isDeleted !== true && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit));
  protected readonly status = computed(() => {
    const rfq = this.record();
    return rfq === null ? null : rfqStatus(rfq);
  });
  protected readonly createdOn = computed(() => {
    const rfq = this.record();
    return rfq === null ? null : instant(rfq.createdAt);
  });
  /** Where it stands in the approval, in a sentence. */
  protected readonly standing = computed(() => {
    const rfq = this.record();
    return rfq === null ? null : approvalNote(rfq);
  });
  protected readonly tab = signal<string | null>('details');
  /** The RFQ whose suppliers can be asked, once it is approved (and after it was sent to some): the Suppliers tab is for it. */
  protected readonly suppliersOf = computed<RfqIdentity | null>(() => {
    const rfq = this.record();
    return rfq !== null && !rfq.isDeleted && (rfq.status === 'approved' || rfq.status === 'sent') ? { id: rfq.id, number: rfq.number } : null;
  });

  protected readonly form = new FormGroup({
    customerId: new FormControl<number | null>(null, { validators: [Validators.required] }),
    rfqTypeId: new FormControl<number | null>(null),
    customerRfqNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    rfqDate: new FormControl<string | null>(null),
    title: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    buyerName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    buyerEmail: new FormControl('', { nonNullable: true, validators: [trimmed(Validators.email), Validators.maxLength(254)] }),
    currency: new FormControl('', { nonNullable: true, validators: [currencyCode] }),
    incoterm: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    incotermPlace: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    shipTo: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
    lines: new FormControl<readonly RfqLineRow[]>([], { nonNullable: true }),
    files: new FormControl<readonly RfqFile[]>([], { nonNullable: true }),
    /** The technical details and the bidder ICV: ten answers, and the documents attached to them. Typed numbers are kept as typed until they are sent. */
    bid: new FormGroup({
      biddingAs: new FormControl<BiddingAs | null>(null),
      specialInstructions: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
      hasTechnicalDeviation: new FormControl<boolean | null>(null),
      bidValidityDays: new FormControl('', { nonNullable: true, validators: [validDays] }),
      bidderIcvType: new FormControl<IcvType | null>(null),
      bidderIcvScore: new FormControl('', { nonNullable: true, validators: [validPercent] }),
      icvCertificateExpiry: new FormControl<string | null>(null),
      isLocalManufacturer: new FormControl<boolean | null>(null),
      prequalification: new FormControl<YesPartialNo | null>(null),
      localSourcing: new FormControl<YesPartialNo | null>(null),
      documents: new FormControl<readonly RfqBidDocument[]>([], { nonNullable: true }),
      /** The additional documents of the technical details and of the bidder ICV: one list for both tabs, each document of a document type. */
      additionalDocuments: new FormControl<readonly RfqBidAdditionalDocument[]>([], { nonNullable: true }),
    }),
    /** The principal's ICV and documents: a part of its own, read apart from the RFQ and only for a person who may see it. */
    principal: new FormGroup({
      icvType: new FormControl<IcvType | null>(null),
      structure: new FormControl<PrincipalStructure | null>(null),
      icvScore: new FormControl('', { nonNullable: true, validators: [validPercent] }),
      documents: new FormControl<readonly RfqPrincipalDocument[]>([], { nonNullable: true }),
    }),
    /**
     * Stands for words typed on the Suppliers tab and not saved there, so that the window's "something is unsaved" counts them (closing asks first) without anything else of what the
     * form holds being taken for saved or not. It is never sent and never shown.
     */
    suppliersUnsaved: new FormControl(false, { nonNullable: true }),
  });

  /** The controls that are the RFQ itself (its details, lines and files): what the window of an RFQ that cannot be changed switches off, and what a save of the RFQ looks at. */
  private readonly ownControls: readonly AbstractControl[] = [
    this.form.controls.customerId,
    this.form.controls.rfqTypeId,
    this.form.controls.customerRfqNumber,
    this.form.controls.rfqDate,
    this.form.controls.title,
    this.form.controls.buyerName,
    this.form.controls.buyerEmail,
    this.form.controls.currency,
    this.form.controls.incoterm,
    this.form.controls.incotermPlace,
    this.form.controls.shipTo,
    this.form.controls.remarks,
    this.form.controls.lines,
    this.form.controls.files,
  ];

  private readonly linesChanged = toSignal(this.form.controls.lines.valueChanges);
  private readonly filesChanged = toSignal(this.form.controls.files.valueChanges);
  private readonly bidDocumentsChanged = toSignal(this.form.controls.bid.controls.documents.valueChanges);
  private readonly additionalDocumentsChanged = toSignal(this.form.controls.bid.controls.additionalDocuments.valueChanges);
  private readonly principalDocumentsChanged = toSignal(this.form.controls.principal.controls.documents.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  protected readonly lines = computed(() => this.linesChanged() ?? this.form.controls.lines.value);
  protected readonly files = computed(() => this.filesChanged() ?? this.form.controls.files.value);
  protected readonly bidDocuments = computed(() => this.bidDocumentsChanged() ?? this.form.controls.bid.controls.documents.value);
  protected readonly additionalDocuments = computed(() => this.additionalDocumentsChanged() ?? this.form.controls.bid.controls.additionalDocuments.value);
  protected readonly principalDocuments = computed(() => this.principalDocumentsChanged() ?? this.form.controls.principal.controls.documents.value);
  protected readonly detailsInvalid = computed(() => this.anyWrong(this.form, DETAIL_FIELDS));
  protected readonly technicalInvalid = computed(() => this.anyWrong(this.form.controls.bid, TECHNICAL_FIELDS));
  protected readonly icvInvalid = computed(() => this.anyWrong(this.form.controls.bid, ICV_FIELDS));
  protected readonly principalInvalid = computed(() => this.anyWrong(this.form.controls.principal, PRINCIPAL_FIELDS));
  /** Something of the RFQ itself (not the bid, not the Suppliers tab) has been changed and not saved. */
  protected readonly ownDirty = computed(() => {
    this.formEvents();
    return this.ownControls.some((control) => control.dirty);
  });
  /** Something of the bid, or of the principal's part, has been changed and not saved. */
  protected readonly bidDirty = computed(() => {
    this.formEvents();
    return this.form.controls.bid.dirty || this.form.controls.principal.dirty;
  });
  /** The server refused something about the lines: their tab says so until they are changed. */
  protected readonly linesRefused = signal(false);

  // --- the bid ------------------------------------------------------------------------------------------------------------------------

  /** The bid as the server last said it: the version a save of it is sent with, and the documents that can be read back. */
  protected readonly bidBaseline = signal<RfqBid>(EMPTY_BID);
  /** The principal's part as the server last said it. */
  private readonly principalBaseline = signal<RfqPrincipal>(EMPTY_PRINCIPAL);
  protected readonly principalStatus = signal<PrincipalStatus>('ready');
  protected readonly principalFailure = signal<string | null>(null);
  /** Whether the person may see the principal's documents: the tab is not made for anybody else, and nothing of it is asked of the server. */
  protected readonly principalVisible = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.principalDocuments.view));
  /** The technical details and the bidder ICV can be typed into: the window is for changing, the RFQ is not deleted, and the person may edit RFQs. */
  protected readonly bidEditable = computed(() => !this.viewing && this.record()?.isDeleted !== true && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit));
  /** The principal's tab can be typed into: as the bid, and the person may change the principal's documents, once they have been read. */
  protected readonly principalEditable = computed(
    () => this.bidEditable() && this.permissions.can(OPERATIONS_PERMISSIONS.principalDocuments.edit) && this.principalStatus() === 'ready',
  );
  /** The footer of the window of an RFQ that cannot be changed has Save bid details: for a person who can change the bid. */
  protected readonly canSaveBid = computed(() => this.reading() && this.bidEditable());
  /** One of the tabs of the bid is the one shown: Save bid details is the filled button then, and Close is plain. */
  protected readonly bidTabShown = computed(() => BID_TABS.includes(this.tab() ?? ''));
  /** What the notice above the tabs of an RFQ that cannot be changed says can still be changed. */
  protected readonly bidNotice = computed(() => {
    if (!this.canSaveBid()) {
      return null;
    }

    const what = this.principalVisible() ? 'the technical details, the bidder ICV and the principal documents' : 'the technical details and the bidder ICV';
    return `You can still change ${what}. Save them with Save bid details.`;
  });
  /** Where a saved document of the bid is read from. Only a saved RFQ has any. */
  protected readonly bidFileUrl = computed<((documentId: number) => string) | null>(() => {
    const rfq = this.record();
    return rfq === null ? null : (documentId) => this.api.bidDocumentUrl(rfq.id, documentId);
  });
  protected readonly principalFileUrl = computed<((documentId: number) => string) | null>(() => {
    const rfq = this.record();
    return rfq === null ? null : (documentId) => this.api.principalDocumentUrl(rfq.id, documentId);
  });
  protected readonly principalSaved = computed(() => this.principalBaseline().documents);
  protected readonly uploadBid = (kind: RfqBidDocumentKind | AdditionalDocumentKind, file: File) => this.api.uploadBidFile(kind, file);
  /** A principal's document is sent as a file with no name worth showing: whatever the server answers with is dropped here, so that nothing downstream can show it. */
  protected readonly uploadPrincipal = (file: File) => this.api.uploadBidFile('principal', file).pipe(map(({ id, contentType, size }) => ({ id, fileName: '', contentType, size })));

  // --- what the buttons of the window do -----------------------------------------------------------------------------------------------

  /** What the window is doing for the person, while it is doing it: one thing at a time. */
  protected readonly acting = signal<'submit' | 'approve' | 'return' | 'check' | 'items' | 'bid' | null>(null);
  /** What the last thing the person asked for was refused with, in words. */
  protected readonly problem = signal<readonly string[]>([]);
  /** What a submit was refused for (`rfq.not_ready`): newer than what the RFQ was opened with, so it is what the list says. */
  private readonly refused = signal<readonly string[] | null>(null);
  /** What is missing before it can be submitted, in words to act on. */
  protected readonly submitProblems = computed(() => this.refused() ?? this.record()?.submitProblems ?? []);
  /** The RFQ is one that can be handed in: a draft or a returned one that is not deleted. */
  private readonly submittable = computed(() => {
    const rfq = this.record();
    return rfq !== null && rfq.isChangeable && !rfq.isDeleted;
  });
  protected readonly showProblems = computed(() => this.submittable() && this.submitProblems().length > 0);
  protected readonly canSubmit = computed(() => this.submittable() && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit));
  /**
   * What is missing is read from what was saved, so while it is not empty the button waits. Unless something has been changed and not saved: that
   * may be what puts it right, and saving first (which is what the button does) says whether it did. (Only the RFQ itself counts: the bid is no part of what an approver approves.)
   */
  protected readonly submitWaits = computed(() => this.acting() !== null || (this.submitProblems().length > 0 && !this.ownDirty()));
  /** The RFQ is waiting, and the person is in the role that approves it: the server says so. */
  protected readonly canDecide = computed(() => {
    const rfq = this.record();
    return rfq !== null && rfq.canApprove && rfq.status === 'submitted' && !rfq.isDeleted;
  });
  /** Whether the person may say they looked at what the reading of the files asked to be looked at. */
  protected readonly canCheck = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit));
  /**
   * The lines that have no item can be completed in the Item window: for an RFQ that is saved (the items are named on lines the server knows), that the person may
   * change, and who may make items where the application can open the window.
   */
  protected readonly canAddItems = computed(() => this.record() !== null && this.canEdit() && this.newItems.canMake());

  /** The customers an RFQ can be made for. What only shows the RFQ holds (a view, one that cannot be changed) asks for nothing: it names its own customer. */
  private readonly customers = toSignal(this.editable() ? this.api.customers().pipe(catchError(() => of<readonly CustomerChoice[]>([]))) : of<readonly CustomerChoice[]>([]), {
    initialValue: [],
  });
  /** The document types a principal's document, or an additional document of the bid, can be of. Asked for only where a person can add one. */
  protected readonly documentTypes = toSignal(
    (this.principalVisible() || this.permissions.can(OPERATIONS_PERMISSIONS.rfq.edit)) && !this.viewing
      ? this.api.documentTypes().pipe(catchError(() => of<readonly DocumentTypeChoice[]>([])))
      : of<readonly DocumentTypeChoice[]>([]),
    { initialValue: [] },
  );
  /** The RFQ types an RFQ can be given, asked for only where the RFQ can be changed. */
  private readonly rfqTypes = toSignal(this.editable() ? this.api.rfqTypes().pipe(catchError(() => of<readonly RfqTypeChoice[]>([]))) : of<readonly RfqTypeChoice[]>([]), {
    initialValue: [],
  });

  /** The types on offer as "code — name", and the one the RFQ already has even if it is no longer offered. */
  protected readonly rfqTypeOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.rfqTypes().map((type) => ({ value: type.id, label: `${type.code} — ${type.name}` }));
    const held = this.record();
    return held?.rfqTypeId != null && !options.some((option) => option.value === held.rfqTypeId)
      ? [...options, { value: held.rfqTypeId, label: held.rfqTypeName ?? 'RFQ type' }]
      : options;
  });

  /** The customers on offer as "ID — name", and the one the RFQ already has even if it is no longer offered. */
  protected readonly customerOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.customers().map((customer) => ({ value: customer.id, label: `${customer.code} — ${customer.name}` }));
    const held = this.record();
    return held !== null && !options.some((option) => option.value === held.customerId)
      ? [...options, { value: held.customerId, label: `${held.customerCode} — ${held.customerName}` }]
      : options;
  });

  /** What a print or an export of this RFQ is asked of: the RFQ's own address. Only a saved RFQ has one. */
  protected readonly exportUrl = computed(() => {
    const rfq = this.record();
    return rfq === null ? null : `${this.api.address()}/${rfq.id}`;
  });
  protected readonly exportPermissions = OPERATIONS_PERMISSIONS.rfq;
  protected readonly exportFileName = computed(() => this.record()?.number ?? 'RFQ');

  /** Where a saved file is read from. Only a saved RFQ has any. */
  protected readonly fileUrl = computed<((fileId: number) => string) | null>(() => {
    const rfq = this.record();
    return rfq === null ? null : (fileId) => this.api.fileUrl(rfq.id, fileId);
  });
  protected readonly upload = (file: File) => this.api.upload(file);

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.here = false));

    const rfq = this.record();
    if (rfq !== null) {
      this.fill(rfq);
      if (this.principalVisible()) {
        void this.loadPrincipal(rfq.id);
      }
    }

    // A currency is written in capitals, whatever is typed.
    this.form.controls.currency.valueChanges.pipe(takeUntilDestroyed()).subscribe((code) => {
      const capitals = code.toUpperCase();
      if (capitals !== code) {
        this.form.controls.currency.setValue(capitals, { emitEvent: false });
      }
    });

    // Everything that can be wrong with the form is looked for when Save is pressed, and the tab that holds the first thing wrong is shown, with the focus on it once the page
    // shows it: a select says it is wrong only after it has been drawn again.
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

    // What was refused about the lines stops being said once they are changed.
    effect(() => {
      this.lines();
      this.linesRefused.set(false);
    });

    // An RFQ that was asked for editing and cannot be changed has the fields of the RFQ itself switched off (the bid is not the RFQ's own: it is switched off, or not, by what the
    // person may do); one that can be changed again (it was returned) has them on.
    effect(() => {
      const off = this.reading();
      for (const control of this.ownControls) {
        if (off) {
          control.disable({ emitEvent: false });
        } else {
          control.enable({ emitEvent: false });
        }
      }
    });

    // The window tells its modal whether something is unsaved: closing asks first. The form modal does the same for the window it makes; the window of an RFQ that cannot be changed
    // has none, and what is typed in the bid, or in the Suppliers tab, is as much the person's.
    effect(() => {
      this.formEvents();
      this.context.modal.setDirty(this.form.dirty);
    });
  }

  /**
   * Makes what the server says what the form holds, apart from what the person has typed in the bid and not saved, and the words of the Suppliers tab: those stay theirs, as
   * they were. (The principal's part is not a part of the RFQ's detail: it is read apart, and is never touched here.)
   */
  private fill(rfq: RfqDetail): void {
    const { bid, principal, suppliersUnsaved } = this.form.controls;
    const keepBid = bid.dirty;
    const keepPrincipal = principal.dirty;
    const keepSuppliers = suppliersUnsaved.dirty;
    const held = rfq.bid ?? EMPTY_BID;

    this.form.reset({
      customerId: rfq.customerId,
      rfqTypeId: rfq.rfqTypeId ?? null,
      customerRfqNumber: rfq.customerRfqNumber ?? '',
      rfqDate: rfq.rfqDate,
      title: rfq.title ?? '',
      buyerName: rfq.buyerName ?? '',
      buyerEmail: rfq.buyerEmail ?? '',
      currency: rfq.currency ?? '',
      incoterm: rfq.incoterm ?? '',
      incotermPlace: rfq.incotermPlace ?? '',
      shipTo: rfq.shipTo ?? '',
      remarks: rfq.remarks ?? '',
      lines: rfq.lines.map(lineRowOf),
      files: rfq.files,
      bid: keepBid ? bid.getRawValue() : bidFormValueOf(held),
      principal: principal.getRawValue(),
      suppliersUnsaved: false,
    });

    if (keepBid) {
      bid.markAsDirty();
    } else {
      this.bidBaseline.set(held);
    }
    if (keepPrincipal) {
      principal.markAsDirty();
    }
    if (keepSuppliers) {
      suppliersUnsaved.markAsDirty();
    }
  }

  /** The answer of the server to something done to the RFQ is what the window shows from now on. */
  private adopt(rfq: RfqDetail): void {
    this.record.set(rfq);
    this.refused.set(null);
    this.fill(rfq);
  }

  /** Reads the principal's ICV and documents, which the RFQ's own answer does not carry. */
  protected async loadPrincipal(rfqId: number): Promise<void> {
    this.principalStatus.set('loading');
    try {
      const principal = await firstValueFrom(this.api.principal(rfqId));
      if (!this.here) {
        return;
      }

      this.principalBaseline.set(principal);
      if (!this.form.controls.principal.dirty) {
        this.form.controls.principal.reset(principalFormValueOf(principal));
      }
      this.principalFailure.set(null);
      this.principalStatus.set('ready');
    } catch (error) {
      if (this.here) {
        this.principalFailure.set(ApiError.from(error).message);
        this.principalStatus.set('failed');
      }
    }
  }

  protected retryPrincipal(): void {
    const rfq = this.record();
    if (rfq !== null) {
      void this.loadPrincipal(rfq.id);
    }
  }

  /**
   * What the Suppliers tab did changed where the RFQ stands: the first enquiry that goes makes it sent. The window reads it again, and the list, which shows
   * its status, is told, as it is after every other thing done to the RFQ here.
   */
  protected async onEnquiries(plan: RfqEnquiryPlan): Promise<void> {
    const rfq = this.record();
    if (rfq === null || plan.rfqStatus === rfq.status) {
      return;
    }

    try {
      const fresh = await firstValueFrom(this.api.get(rfq.id));
      this.adopt(fresh);
      this.context.modal.notifySaved(fresh);
    } catch {
      // The tab goes on working; the list shows the status the next time it is read.
    }
  }

  /**
   * What was decided on the Suppliers tab and not saved is something that would be lost: closing the window asks first, as it does for what the form holds. It is kept in a control
   * of its own, so that it adds to what else is unsaved and never takes it away.
   */
  protected onEnquiriesDirty(dirty: boolean): void {
    const marker = this.form.controls.suppliersUnsaved;
    if (dirty) {
      marker.markAsDirty();
    } else {
      marker.markAsPristine();
    }
  }

  protected setLines(lines: readonly RfqLineRow[]): void {
    this.form.controls.lines.setValue(lines);
    this.form.controls.lines.markAsDirty();
  }

  protected setFiles(files: readonly RfqFile[]): void {
    this.form.controls.files.setValue(files);
    this.form.controls.files.markAsDirty();
  }

  protected setBidDocuments(documents: readonly RfqBidDocument[]): void {
    this.form.controls.bid.controls.documents.setValue(documents);
    this.form.controls.bid.controls.documents.markAsDirty();
  }

  protected setAdditionalDocuments(documents: readonly RfqBidAdditionalDocument[]): void {
    this.form.controls.bid.controls.additionalDocuments.setValue(documents);
    this.form.controls.bid.controls.additionalDocuments.markAsDirty();
  }

  protected setPrincipalDocuments(documents: readonly RfqPrincipalDocument[]): void {
    this.form.controls.principal.controls.documents.setValue(documents);
    this.form.controls.principal.controls.documents.markAsDirty();
  }

  /** Whether one of these fields of a part of the form has been looked at and is wrong. */
  private anyWrong(group: AbstractControl, fields: readonly string[]): boolean {
    this.formEvents();
    return fields.some((name) => {
      const control = group.get(name);
      return control !== null && control.touched && control.invalid;
    });
  }

  /** The tab that holds the first thing that is wrong, in the order of the tabs. The first tab when nothing is found: it is where the form's own checks are. */
  private firstWrongTab(): string {
    const wrongIn = (group: AbstractControl, fields: readonly string[]): boolean => fields.some((name) => group.get(name)?.invalid === true);
    if (wrongIn(this.form, DETAIL_FIELDS)) {
      return 'details';
    }
    if (wrongIn(this.form.controls.bid, TECHNICAL_FIELDS)) {
      return 'technical';
    }
    if (wrongIn(this.form.controls.bid, ICV_FIELDS)) {
      return 'icv';
    }
    return this.principalVisible() && wrongIn(this.form.controls.principal, PRINCIPAL_FIELDS) ? 'principal' : 'details';
  }

  /** Shows the tab that holds what is wrong, and puts the focus on it once the page shows it. */
  private revealWhatIsWrong(): void {
    this.tab.set(this.firstWrongTab());
    afterNextRender(() => void focusFirstInvalid(this.host.nativeElement), { injector: this.injector });
  }

  // --- saving ------------------------------------------------------------------------------------------------------------------------

  private inputOf(value: ReturnType<typeof this.form.getRawValue>): RfqInput {
    return {
      customerId: value.customerId as number,
      rfqTypeId: value.rfqTypeId,
      customerRfqNumber: textOrNull(value.customerRfqNumber),
      rfqDate: value.rfqDate,
      title: textOrNull(value.title),
      buyerName: textOrNull(value.buyerName),
      buyerEmail: textOrNull(value.buyerEmail),
      currency: textOrNull(value.currency)?.toUpperCase() ?? null,
      incoterm: textOrNull(value.incoterm),
      incotermPlace: textOrNull(value.incotermPlace),
      shipTo: textOrNull(value.shipTo),
      remarks: textOrNull(value.remarks),
      // Both lists are always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
      lines: value.lines.map(lineInputOf),
      fileIds: value.files.map((file) => file.id),
    };
  }

  /** Sends what the form holds of the RFQ itself: a new RFQ, or a change to this one, with the version it was read at. */
  private persist(value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqDetail>> {
    const record = this.record();
    const input = this.inputOf(value);
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }));
  }

  /** Sends the technical details and the bidder ICV, with the version they were read at, and shows them as the server kept them. */
  private async persistBid(): Promise<FormSaveResult<RfqBid>> {
    const rfq = this.record() as RfqDetail;
    const group = this.form.controls.bid;
    const saved = await saveRecord(this.api.saveBid(rfq.id, bidInputOf(group.getRawValue(), this.bidBaseline().version)));
    if (saved.ok) {
      const bid = saved.value as RfqBid;
      this.bidBaseline.set(bid);
      this.record.update((current) => (current === null ? current : { ...current, bid }));
      group.reset(bidFormValueOf(bid));
    }
    return saved;
  }

  /** Sends the principal's ICV and documents, with the version they were read at, and shows them as the server kept them. */
  private async persistPrincipal(): Promise<FormSaveResult<RfqPrincipal>> {
    const rfq = this.record() as RfqDetail;
    const group = this.form.controls.principal;
    const saved = await saveRecord(this.api.savePrincipal(rfq.id, principalInputOf(group.getRawValue(), this.principalBaseline().version)));
    if (saved.ok) {
      const principal = saved.value as RfqPrincipal;
      this.principalBaseline.set(principal);
      group.reset(principalFormValueOf(principal));
    }
    return saved;
  }

  /**
   * Saves what changed of the bid, the technical details and the bidder ICV first and then the principal's part, and stops at the first the server refuses. What was kept before
   * the refusal is said first (`rfqKept`: the RFQ itself was, a moment ago), so that the person knows what is saved and what is not.
   */
  private async saveBidParts(rfqKept: boolean): Promise<FormSaveResult<null>> {
    let bidKept = false;
    if (this.form.controls.bid.dirty) {
      const saved = await this.persistBid();
      if (!saved.ok) {
        return this.refusedPart(saved, 'bid', 'its bid details were not', keptWords(rfqKept, false));
      }
      bidKept = true;
    }

    if (this.form.controls.principal.dirty) {
      const saved = await this.persistPrincipal();
      if (!saved.ok) {
        return this.refusedPart(saved, 'principal', 'the principal documents were not', keptWords(rfqKept, bidKept));
      }
    }

    return { ok: true, value: null };
  }

  /** A part of the bid was refused: said with what was kept before it, and the words about its fields put where the form finds them. */
  private refusedPart(refused: FormSaveRefusal, part: 'bid' | 'principal', failed: string, kept: string | null): FormSaveRefusal {
    const placed = placeOnPart(refused, part);
    if (kept === null) {
      return placed;
    }

    const reason = placed.message ?? (placed.fieldErrors === undefined ? '' : 'Put right what is marked.');
    return { ok: false, message: `${kept}, but ${failed}.${reason === '' ? '' : ` ${reason}`}`, fieldErrors: placed.fieldErrors };
  }

  /**
   * One Save does what changed, one part after another: the RFQ itself (when it is new, or its details, lines or files changed; or when nothing at all changed, which is what
   * Save has always done), then the bid, then the principal's part. A new RFQ that was made becomes the RFQ the window is about, so that when a later part is refused the next Save
   * changes it and does not make another; the list is told, since the window stays open.
   */
  private async saveInSteps(value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqDetail>> {
    const before = this.record();
    const bidWanted = this.bidDirty();
    let rfqKept = false;

    if (before === null || this.ownDirty() || !bidWanted) {
      const result = await this.persist(value);
      if (!result.ok) {
        const said = sayAboutLines(result);
        // The tab of the lines says so, as the tab of a field that is wrong does. It is set after the lines have been looked at again.
        if (said.aboutLines) {
          queueMicrotask(() => this.linesRefused.set(true));
        }
        return said.result;
      }

      const rfq = result.value as RfqDetail;
      if (!bidWanted) {
        // The number is given by the server when the RFQ is first saved, so it is said here, where it is known: the form modal reads its own
        // words before this view is drawn again.
        this.notifications.success(`${rfq.number} ${before === null ? 'added' : 'saved'}.`);
        return result;
      }

      this.adopt(rfq);
      this.context.modal.notifySaved(rfq);
      rfqKept = true;
    }

    const saved = await this.saveBidParts(rfqKept);
    if (!saved.ok) {
      return saved;
    }

    const rfq = this.record() as RfqDetail;
    this.notifications.success(`${rfq.number} ${before === null ? 'added' : 'saved'}.`);
    return { ok: true, value: rfq };
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqDetail>> => {
    if (!this.editable()) {
      // A view has no Save, and one that was asked for editing and cannot be changed has none either: nothing gets here, and nothing is sent if it does.
      return { ok: false, message: this.notice() ?? 'This RFQ cannot be changed now.' };
    }

    this.linesRefused.set(false);
    return this.saveInSteps(value);
  };

  /**
   * Save bid details, in the window of an RFQ that cannot be changed: what was changed in the bid and in the principal's part is saved, one after the other, and the window stays
   * open. What is wrong is looked for first and shown where it is; what the server refuses is said as Save says it.
   */
  protected async saveBidDetails(): Promise<void> {
    const rfq = this.record();
    if (rfq === null || this.acting() !== null || !this.bidDirty()) {
      return;
    }

    const { bid, principal } = this.form.controls;
    bid.markAllAsTouched();
    principal.markAllAsTouched();
    if (bid.invalid || principal.invalid) {
      this.revealWhatIsWrong();
      return;
    }

    this.acting.set('bid');
    this.context.modal.setBusy(true);
    this.problem.set([]);
    try {
      const saved = await this.saveBidParts(false);
      if (saved.ok) {
        this.notifications.success('Bid details saved');
      } else {
        this.showRefusal(saved);
        if (this.form.invalid) {
          this.revealWhatIsWrong();
        }
      }
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
    }
  }

  // --- what the buttons of the window do -----------------------------------------------------------------------------------------------

  /**
   * Hands the RFQ to the people who approve it. What the person changed and did not save is saved first, and what is sent is the version that save
   * answered with (a save that is refused stops it, and says why as Save does). If the save shows that something is still missing, nothing is sent: the
   * RFQ is saved, and the list of what is missing says what to put right.
   */
  protected submitForApproval(): Promise<void> {
    return this.perform(
      'submit',
      async () => {
        let rfq = this.record() as RfqDetail;
        if (this.ownDirty()) {
          const saved = await this.saveUnsaved();
          if (saved === null) {
            return null;
          }

          rfq = saved;
          if (rfq.submitProblems.length > 0) {
            this.notifications.info('RFQ saved. Put right what is listed, then submit it.');
            this.context.modal.notifySaved(rfq);
            return null;
          }
        }

        return firstValueFrom(this.api.submit(rfq.id, rfq.version));
      },
      'Submitted for approval',
    );
  }

  /** One of the people in the role that approves RFQs accepts it. */
  protected approve(): Promise<void> {
    return this.perform('approve', () => firstValueFrom(this.api.approve((this.record() as RfqDetail).id)), 'RFQ approved');
  }

  /** The same people send it back, saying why: the reason is kept with the RFQ and shown to whoever made it. */
  protected async sendBack(): Promise<void> {
    const reason = await this.confirm.askReason({
      title: 'Return this RFQ?',
      message: 'It goes back to the person who made it, who can change it and submit it again. The reason is kept with the RFQ.',
      label: 'Why is it going back?',
      confirmLabel: 'Return',
      maxLength: 500,
    });
    if (reason === null) {
      return;
    }

    await this.perform('return', () => firstValueFrom(this.api.sendBack((this.record() as RfqDetail).id, reason.trim())), 'RFQ returned');
  }

  /**
   * The person says they looked at what the reading of the files asked them to look at. What is missing before a submit changes with it, so the RFQ is
   * read again, and only what the check changed is taken from the answer: what the person has typed is theirs.
   */
  protected async markChecked(): Promise<void> {
    const rfq = this.record();
    const read = rfq?.import ?? null;
    if (rfq === null || read === null || this.acting() !== null) {
      return;
    }

    this.acting.set('check');
    this.problem.set([]);
    try {
      const reading = await firstValueFrom(this.api.markChecked(read.id));
      this.record.update((current) => (current === null ? current : { ...current, import: reading }));
      try {
        const fresh = await firstValueFrom(this.api.get(rfq.id));
        this.refused.set(null);
        this.record.update((current) => (current === null ? current : { ...current, import: fresh.import ?? reading, submitProblems: fresh.submitProblems }));
      } catch {
        // The check is made; what is missing is read again the next time the RFQ is opened.
      }
    } catch (error) {
      this.problem.set([refusalWords(ApiError.from(error), this.ownDirty())]);
    } finally {
      this.acting.set(null);
    }
  }

  /**
   * Saves what the person changed of the RFQ itself and did not save, and shows the RFQ as that save answered. Null when that cannot be done: what the RFQ holds is not right
   * (the first tab says what is wrong) or the server refused it (said as Save says it).
   */
  private async saveUnsaved(): Promise<RfqDetail | null> {
    for (const control of this.ownControls) {
      control.markAsTouched();
    }
    if (this.ownControls.some((control) => control.invalid)) {
      this.revealWhatIsWrong();
      return null;
    }

    const saved = await this.persist(this.form.getRawValue());
    if (!saved.ok) {
      this.showRefusal(saved);
      return null;
    }

    const rfq = saved.value as RfqDetail;
    this.adopt(rfq);
    return rfq;
  }

  /**
   * Makes the items the lines still lack in the Item window, one item after another, as an import does (`RfqNewItems`, docs/adr/0053): the lines whose window was closed,
   * those a person who could not make items left, those that were typed. What was changed and not saved is saved first, as Submit does, so that the windows are for the
   * lines as they are now; a save that is refused stops it, and says why as Save does. The items are named on the lines by the RFQ's own save, and the window then shows
   * the RFQ as the server says it is. It is busy meanwhile, so that it is not closed from under the windows.
   */
  protected async addMissingItems(): Promise<void> {
    const rfq = this.record();
    if (rfq === null || this.acting() !== null) {
      return;
    }

    this.acting.set('items');
    this.context.modal.setBusy(true);
    this.problem.set([]);
    try {
      if (this.ownDirty()) {
        const saved = await this.saveUnsaved();
        if (saved === null) {
          return;
        }
        this.context.modal.notifySaved(saved);
      }

      const outcome = await this.makeItems(rfq.id);
      // When windows were closed without saving and nothing else was done, nothing is different. Otherwise the items have been named, or nothing could be done at all (which
      // can be because somebody moved the RFQ on meanwhile): the window shows it as the server says it is now.
      if (this.here && (outcome.made > 0 || outcome.left === 0)) {
        await this.readAgain(rfq.id);
      }
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
      if (this.here) {
        this.keepFocus();
      }
    }
  }

  /**
   * The button that was pressed is gone once every line has its item, and focus goes with it, to the page behind the window, where a person who works with the keyboard
   * would find themselves. So when that has happened it is put on the tab they are on.
   */
  private keepFocus(): void {
    afterNextRender(
      () => {
        const doc = this.host.nativeElement.ownerDocument;
        if (doc.activeElement === null || doc.activeElement === doc.body) {
          this.host.nativeElement.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')?.focus();
        }
      },
      { injector: this.injector },
    );
  }

  private async makeItems(rfqId: number): Promise<NewItemsOutcome> {
    try {
      return await this.newItems.complete(rfqId, () => this.here);
    } catch {
      // What went wrong was said where it happened; what the server holds now is what the window shows next.
      return { made: 0, left: 0 };
    }
  }

  /** Shows the RFQ as the server says it is now: with the items named on its lines, or where it stands if somebody else moved it on. */
  private async readAgain(rfqId: number): Promise<void> {
    try {
      const fresh = await firstValueFrom(this.api.get(rfqId));
      this.adopt(fresh);
      this.context.modal.notifySaved(fresh);
    } catch (error) {
      const why = ApiError.from(error).message.trim();
      this.problem.set([`The RFQ could not be read again: ${why}${/[.!?]$/.test(why) ? '' : '.'} Close it and open it again to see its lines.`]);
    }
  }

  /**
   * Does one thing to the RFQ, one at a time, with the window busy (it cannot be closed meanwhile): what the server answers is what the window shows
   * from then on, the list that opened it is told to load again, and the person is told what was done. What is refused is said in words; a refusal that
   * says somebody else got there first also shows the RFQ as it is now.
   */
  private async perform(action: 'submit' | 'approve' | 'return', run: () => Promise<RfqDetail | null>, done: string): Promise<void> {
    if (this.acting() !== null) {
      return;
    }

    this.acting.set(action);
    this.context.modal.setBusy(true);
    this.problem.set([]);
    this.refused.set(null);
    try {
      const rfq = await run();
      if (rfq !== null) {
        this.adopt(rfq);
        this.notifications.success(done);
        this.context.modal.notifySaved(rfq);
      }
    } catch (error) {
      await this.refuse(ApiError.from(error));
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
    }
  }

  private async refuse(failure: ApiError): Promise<void> {
    if (failure.code === 'rfq.not_ready') {
      // The list "Before you can submit" says what is missing, and it is the list the server has just worked out.
      this.refused.set(failure.fieldErrors['rfq'] ?? [failure.message]);
      return;
    }

    const unsaved = this.ownDirty();
    this.problem.set([refusalWords(failure, unsaved)]);
    const rfq = this.record();
    if (OUT_OF_DATE.includes(failure.code) && !unsaved && rfq !== null) {
      try {
        this.adopt(await firstValueFrom(this.api.get(rfq.id)));
        this.context.modal.notifySaved(this.record());
      } catch {
        // What was said is true all the same.
      }
    }
  }

  /** What a save was refused for, shown as Save shows it: beside the fields it is about, and the rest above the tabs. */
  private showRefusal(result: Extract<FormSaveResult, { readonly ok: false }>): void {
    const said = sayAboutLines(result);
    if (said.aboutLines) {
      queueMicrotask(() => this.linesRefused.set(true));
    }
    const unplaced = applyServerErrors(this.form, said.result.fieldErrors);
    this.problem.set([...(result.message ? [result.message] : []), ...unplaced]);
  }
}
