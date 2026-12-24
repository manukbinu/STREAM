import { Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { ApiError, FileDownloads } from '@erp/core';
import { saveRecord } from '@erp/core/records';
import {
  Alert,
  Button,
  Card,
  ConfirmService,
  DescriptionItem,
  DescriptionList,
  FormGrid,
  FormModal,
  FormSpan,
  Icon,
  MenuButton,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  StatusBadge,
  Tab,
  TabContent,
  Tabs,
  TextInput,
  Textarea,
  UI_TEXT,
  applyServerErrors,
  focusFirstInvalid,
  formatDate,
  injectRecordModal,
  provideValidationMessages,
  type FormSaveResult,
  type MenuItem,
} from '@erp/ui';
import { firstValueFrom, lastValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { countWords, totalWords } from '../price-comparisons/comparison-models';
import { LiveFigures } from '../record-parts/live-figures';
import { RecordChain, stepOf, type RecordKind } from '../record-parts/record-chain';
import { RecordMails, type RecordMail } from '../record-parts/record-mails';
import { VersionChoice } from '../record-parts/version-choice';
import { fileKindOf } from '../rfqs/rfq-bid-models';
import { mayHaveGone } from '../rfqs/rfq-enquiry-words';
import { moment, versionName } from '../supplier-quotations/quotation-models';
import { PROPOSAL_MESSAGES, ProposalDecisions } from './proposal-decisions';
import { ProposalFiles } from './proposal-files';
import { ProposalFinaliseDialog, type CustomerOrder } from './proposal-finalise-dialog';
import { ProposalItemDialog, type ProposalItemData } from './proposal-item-dialog';
import { ProposalItems } from './proposal-items';
import {
  MAX_CHANGE_NOTE,
  MAX_CONTACT_NAME,
  MAX_PROPOSAL_BODY,
  MAX_PROPOSAL_REASON,
  MAX_PROPOSAL_SUBJECT,
  MAX_TERMS_LINE,
  proposalStatus,
  proposalVersionName,
  validityWords,
  versionDescription,
  type ProposalDetail,
  type ProposalFigures,
  type ProposalFile,
  type ProposalItem,
  type ProposalVersion,
  type ProposalWording,
} from './proposal-models';
import { ProposalSentDialog, type ProposalSentData } from './proposal-sent-dialog';
import { ProposalTermsList } from './proposal-terms';
import { ProposalVersionStanding } from './proposal-version';
import { COST_SHEET_OPEN, NEEDS_ACKNOWLEDGEMENT, NOT_READY, PRICES_CHANGED, isOutOfDate, outcomeNote, proposalRefusal, wasTried } from './proposal-words';
import { ProposalsApi } from './proposals-api';

/** What the window is doing for the person, while it does it: one thing at a time. */
type Acting = 'document' | 'mark' | 'send' | 'revision' | 'remove' | 'finalise' | 'not_accepted' | 'reopen' | 'files' | 'version';

/** The refusals after which the figures are asked for again: they are no longer the ones the person was looking at. */
const LOOK_AGAIN: ReadonlySet<string> = new Set([PRICES_CHANGED, NOT_READY]);

const FORMATS: readonly MenuItem[] = [
  { id: 'pdf', label: 'PDF', icon: 'file-text' },
  { id: 'xlsx', label: 'Excel (.xlsx)', icon: 'table' },
];

/** What a person decided in a version, without what is worked out from it. */
const decidedIn = (version: ProposalVersion): string => JSON.stringify({ ...version, figures: null });

/**
 * What the customer of an RFQ is offered, in the whole window (docs/adr/0071). The prices are those of the approved cost sheet and are never changed here; everything else can be: how single items read, the VAT,
 * the terms and the mail. What is entered is worked out by the server a moment later, and saved with Save.
 *
 * Send hands it to the customer from the company's mailbox, with the prices the person was looking at: if the cost sheet says anything else meanwhile, nothing is sent and the new prices are shown. What is
 * doubtful is asked about first. It can also be marked as sent another way. After that the version is only looked at: a new revision begins the next round, for the price comparison and the cost sheet as well,
 * and Finalise or Not accepted ends the work on all three. Everything a button does is done at once and one at a time, and the window then shows what the server answered.
 */
@Component({
  selector: 'erp-proposal-form',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    Card,
    DescriptionItem,
    DescriptionList,
    FormGrid,
    FormModal,
    FormSpan,
    Icon,
    MenuButton,
    ProposalFiles,
    ProposalItems,
    ProposalTermsList,
    ProposalVersionStanding,
    RecordChain,
    RecordMails,
    StatusBadge,
    Tab,
    TabContent,
    Tabs,
    TextInput,
    Textarea,
    VersionChoice,
  ],
  providers: [provideValidationMessages(PROPOSAL_MESSAGES)],
  templateUrl: './proposal-form.html',
  styleUrl: './proposal-form.scss',
})
export class ProposalForm {
  private readonly api = inject(ProposalsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly text = inject(UI_TEXT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly rights = OPERATIONS_PERMISSIONS.proposal;
  protected readonly context = injectRecordModal<ProposalDetail, ProposalDetail>();
  protected readonly limits = { line: MAX_TERMS_LINE, contact: MAX_CONTACT_NAME, subject: MAX_PROPOSAL_SUBJECT, body: MAX_PROPOSAL_BODY };
  protected readonly formats = FORMATS;

  /** The proposal as the server last said it, with the version that is shown. One is never made in this window (that is `ProposalAddDialog`), so there always is one. */
  protected readonly record = signal(this.context.record as ProposalDetail);
  protected readonly version = computed(() => this.record().shown);
  private readonly viewing = this.context.mode === 'view';
  protected readonly tab = signal<string | null>('items');

  protected readonly decisions = new ProposalDecisions();
  protected readonly form = this.decisions.form;
  protected readonly workings = new LiveFigures(this.decisions, (input) => this.api.preview(this.record().id, input));
  protected readonly figures = this.workings.figures;

  protected readonly acting = signal<Acting | null>(null);
  /** What the last thing the person asked for was refused with, in words. */
  protected readonly problem = signal<readonly string[]>([]);
  protected readonly notWorkedOut = computed<readonly string[]>(() => {
    const refused = this.workings.refused();
    if (refused === null) {
      return [];
    }
    const about = this.decisions.sentences(refused.failure.fieldErrors, refused.sent);
    return about.length > 0 ? about : [proposalRefusal(refused.failure, true)];
  });
  private readonly refusal = viewChild('refusal', { read: ElementRef<HTMLElement> });
  private readonly toDo = viewChild<ElementRef<HTMLElement>>('toDo');

  // --- what the person may do ------------------------------------------------------------------------------------------------------------

  protected readonly isLatest = computed(() => this.version().number === this.record().latestRevision);
  /** Nobody has said yet how it ends. */
  private readonly isOpen = computed(() => !this.record().isDeleted && (this.record().status === 'draft' || this.record().status === 'sent'));
  private readonly isWithCustomer = computed(() => this.isOpen() && this.isLatest() && this.record().status === 'sent');
  private readonly mayEdit = computed(() => !this.record().isDeleted && this.permissions.can(this.rights.edit));
  private readonly maySend = computed(() => !this.record().isDeleted && this.permissions.can(this.rights.send));

  /** What the customer reads can be changed. */
  protected readonly editable = computed(() => !this.viewing && this.mayEdit() && this.version().isChangeable);
  /** The address and the words of the mail can: also after it came back. */
  protected readonly mailEditable = computed(() => !this.viewing && this.mayEdit() && this.version().mailIsChangeable);
  protected readonly canEdit = computed(() => this.mayEdit() && this.version().mailIsChangeable);
  protected readonly canSend = computed(() => this.maySend() && this.version().canBeSent);
  /** One that may be on its way is not marked as anything: nobody knows yet whether it went. */
  protected readonly canMark = computed(() => this.maySend() && this.version().mailIsChangeable);
  protected readonly canRevise = computed(() => this.isWithCustomer() && this.version().sending !== 'sending' && this.mayEdit());
  protected readonly canRemove = computed(() => this.isLatest() && this.record().canRemoveRevision && this.mayEdit());
  protected readonly canEnd = computed(() => this.isWithCustomer() && this.permissions.can(this.rights.finalise));
  protected readonly canReopen = computed(() => this.isLatest() && !this.record().isDeleted && !this.isOpen() && this.permissions.can(this.rights.reopen));
  protected readonly canAttach = computed(() => this.isLatest() && this.isOpen() && this.mayEdit());

  /** Why nothing can be changed, in a window that was opened for editing. That it has ended is said anyway. */
  protected readonly notice = computed(() => {
    if (this.viewing || this.mailEditable()) {
      return null;
    }
    return this.record().isDeleted
      ? 'This proposal is deleted, so it cannot be changed.'
      : !this.mayEdit()
        ? 'You can look at this proposal. You may not change it.'
        : this.isWithCustomer() && this.canRevise()
          ? 'It has gone to the customer, so it stays as it was sent. Choose New revision to change it.'
          : null;
  });
  /** Another page can be gone to without leaving anything out. (A window that is opened from the address closes with its page, without asking.) */
  protected readonly linked = computed(() => !this.decisions.dirty() && this.acting() === null);

  // --- what it says ---------------------------------------------------------------------------------------------------------------------

  /** What can be looked at as a file: a try until it goes out, and then the very thing the customer got. */
  protected readonly document = computed(() => (this.version().isChangeable ? 'Preview' : 'Document'));
  protected readonly status = computed(() => proposalStatus(this.record()));
  protected readonly outcome = computed(() => outcomeNote(this.record()));
  protected readonly versions = computed(() => this.record().versions.map((version) => ({ number: version.number, description: versionDescription(version) })));
  protected readonly made = computed(() => `${moment(this.record().createdAt)}, by ${this.record().createdByName}`);
  protected readonly replied = computed(() => {
    const { repliedAt } = this.record();
    return repliedAt === null ? null : moment(repliedAt);
  });
  /** Until when the version that is shown stands: from the day it was sent, or from today while it has not been. */
  protected readonly valid = computed(() => (this.version().sentAt === null ? null : validityWords(this.figures())));
  protected readonly validityHint = computed(() => {
    const { validUntil } = this.figures();
    return validUntil === null ? 'Left empty, the customer is not told how long it is valid.' : `Until ${formatDate(validUntil)}${this.version().sentAt === null ? ', if it is sent today' : ''}.`;
  });
  protected readonly subjectHint = computed(() => `It has to contain ${this.record().number}. A reference is added at its end, so that the customer's reply is found.`);
  /** A revision begins with the prices of the one before, and it is said where they are changed, to whoever may go there. */
  protected readonly howToGoOn = computed(() =>
    this.version().number > 0 && this.figures().problems.some((problem) => problem.code === COST_SHEET_OPEN) && this.isInChain('cost_sheet')
      ? 'For other prices, change the profit or the charges in the cost sheet. For other items, quantities or suppliers, begin with the price comparison: choose Change again there. Then have the cost sheet approved.'
      : null,
  );
  protected readonly mails = computed<readonly RecordMail<ProposalFile>[]>(() => this.record().mails.map((mail) => ({ ...mail, versionNumber: mail.revision })));
  /** What a person who cannot see the table is told when something they entered has changed the figures. */
  protected readonly told = computed(() => {
    const { total, totalWithVat, offeredCount, itemCount } = this.figures();
    return !this.editable() || total === null ? '' : `Total: ${totalWords(totalWithVat ?? total, this.figures())} for ${countWords(offeredCount, itemCount)} items.`;
  });
  /** "Revision 1 of PRP-26-00001": what a question asks about. */
  private readonly name = computed(() => proposalVersionName(this.record().number, this.version().number));

  constructor() {
    this.workings.start(this.version());
  }

  /** The way from the RFQ to this proposal shows this record: what is on it is not said a second time. */
  protected isInChain(kind: RecordKind): boolean {
    return stepOf(this.record().chain, kind) !== null;
  }

  /** What the server answered is what the window shows from now on. */
  private adopt(proposal: ProposalDetail): void {
    this.record.set(proposal);
    this.workings.start(proposal.shown);
  }

  /** Shows the proposal as it is after something was done with it, says so, and has the list behind the window read it again. */
  private tellOf(proposal: ProposalDetail, words: string): void {
    this.adopt(proposal);
    this.context.modal.notifySaved(proposal);
    this.notifications.success(words);
  }

  // --- saving ---------------------------------------------------------------------------------------------------------------------------

  protected readonly save = async (): Promise<FormSaveResult<ProposalDetail>> => {
    const record = this.record();
    if (!this.decisions.dirty() || !this.mailEditable()) {
      // Nothing was changed, or nothing can be: there is nothing to send, and Save closes the window as it always does.
      return { ok: true, value: record };
    }

    const input = this.decisions.input();
    const saved = await saveRecord(this.api.update(record.id, { ...input, version: record.version }));
    if (saved.ok) {
      this.notifications.success(`${record.number} saved.`);
      return saved;
    }
    return saved.fieldErrors === undefined ? saved : { ...saved, fieldErrors: this.decisions.place(saved.fieldErrors, input) };
  };

  // --- looking --------------------------------------------------------------------------------------------------------------------------

  /** Another version is asked for. What was typed for this one and not saved would be lost, so that is asked about first. */
  protected async look(number: number): Promise<void> {
    if (this.acting() === null && (await this.mayBeLost('It is lost when you look at another version.'))) {
      await this.exclusively('version', async () => this.adopt(await firstValueFrom(this.api.get(this.record().id, number))));
    }
  }

  /**
   * Shows the proposal as the customer gets it: a PDF in a tab of its own, an Excel file saved. One that has gone to the customer is the very file they got; until then it is made of what is on screen, and says
   * that it is a draft.
   */
  protected async openDocument(format: string): Promise<void> {
    const type = format === 'pdf' ? 'pdf' : 'xlsx';
    await this.exclusively('document', async () => {
      const { id, number, files, isDeleted } = this.record();
      const kept = files
        .filter((file) => file.kind === 'document' && file.revision === this.version().number && (fileKindOf(file.contentType) === 'PDF') === (type === 'pdf'))
        .sort((one, other) => other.id - one.id)[0] as ProposalFile | undefined;
      if (kept !== undefined) {
        this.tellOfFile(await this.downloads.view(this.api.fileUrl(id, kept.id), kept.fileName), type, kept.fileName);
        return;
      }

      // A deleted one is made as it is saved: nothing on screen can be tried out in it.
      if (!isDeleted && (await this.ready()) === null) {
        return;
      }
      const { blob, fileName } = await this.api.document(id, type, isDeleted ? null : this.decisions.input());
      const name = fileName ?? `${number}.${type}`;
      if (type === 'pdf') {
        this.tellOfFile(this.downloads.show(blob, name), type, name);
      } else {
        this.downloads.keep(blob, name);
        this.tellOfFile('saved', type, name);
      }
    });
  }

  private tellOfFile(done: 'opened' | 'saved', type: 'pdf' | 'xlsx', name: string): void {
    if (done === 'saved' && type === 'pdf') {
      this.notifications.warning(this.text.exportBlocked);
    } else if (done === 'saved') {
      this.notifications.success(`The proposal was saved as ${name}.`);
    }
  }

  protected async download(file: ProposalFile): Promise<void> {
    try {
      await this.downloads.save(this.api.fileUrl(this.record().id, file.id), file.fileName);
    } catch (error) {
      this.say([proposalRefusal(ApiError.from(error))]);
    }
  }

  // --- how it reads ---------------------------------------------------------------------------------------------------------------------

  /** Opens how one item reads, to put it in other words. */
  protected async openItem(item: ProposalItem): Promise<void> {
    const dialog = this.modals.open<ProposalItemDialog, ProposalWording, ProposalItemData>(ProposalItemDialog, {
      title: `How item ${item.number} reads`,
      mode: 'edit',
      size: 'lg',
      data: { item, figures: this.figures() },
    });
    const reading = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (reading !== undefined) {
      this.decisions.reword(item, reading);
    }
  }

  // --- to the customer ------------------------------------------------------------------------------------------------------------------

  /** Sends the proposal, with what is on screen, after a yes: the first time, or once more when it came back or when nobody knows whether it went. */
  protected async send(): Promise<void> {
    const figures = await this.exclusively('send', () => this.readyToMail());
    if (figures === undefined || figures === null) {
      return;
    }

    const { recipient, cc } = this.decisions.input();
    const { sending, isChangeable } = this.version();
    const warnings = figures.warnings.map((warning) => warning.message);
    const after = sending === 'sending' ? 'If it has gone already, it does not go a second time.' : isChangeable ? 'After that only a new revision can change it.' : 'The proposal itself is the one that was sent before.';
    const yes = await this.confirm.ask({
      title: `Send ${this.name()} to the customer?`,
      message: `It goes to ${[recipient, ...cc].join(', ')} from the company's mailbox, as PDF and Excel. ${after}${warnings.length === 0 ? '' : ' Look at this first:'}`,
      points: warnings,
      confirmLabel: warnings.length === 0 ? 'Send' : 'Send as it is',
      cancelLabel: 'Not yet',
      tone: warnings.length === 0 ? 'default' : 'danger',
    });
    if (yes) {
      await this.exclusively('send', () => this.deliver(warnings.length > 0));
    }
  }

  /** The mail service is asked. Whatever comes of that, what is on screen is saved by then: so the proposal is read again, and says itself where it stands. */
  private async deliver(acknowledged: boolean): Promise<void> {
    const { id, version, shown } = this.record();
    try {
      const sent = await firstValueFrom(this.api.send(id, { ...this.decisions.input(), version, stamp: this.figures().stamp, acknowledgeWarnings: acknowledged }));
      this.tellOf(sent, `${this.name()} is sent to the customer.`);
    } catch (error) {
      const failure = ApiError.from(error);
      if (failure.code === NEEDS_ACKNOWLEDGEMENT && !acknowledged) {
        // Something was seen only now, such as a supplier that is named in the new words of a mail that came back.
        if (await this.confirm.ask({ title: 'Send it as it is?', message: failure.message, confirmLabel: 'Send as it is', cancelLabel: 'Not yet', tone: 'danger' })) {
          await this.deliver(true);
        }
        return;
      }
      if (!wasTried(failure) && !mayHaveGone(failure)) {
        throw failure;
      }

      await this.readAgain();
      const now = this.version();
      if (now.attempts === shown.attempts || now.lastError === null) {
        this.say([failure.message]);
      }
    }
  }

  /** The person sends it themself, such as through the customer's portal: it is kept as if it had been mailed. */
  protected async markSent(): Promise<void> {
    const figures = await this.exclusively('mark', () => this.ready());
    if (figures === undefined || figures === null) {
      return;
    }

    const dialog = this.modals.open<ProposalSentDialog, string, ProposalSentData>(ProposalSentDialog, {
      title: `Mark ${this.name()} as sent another way`,
      mode: 'create',
      size: 'md',
      data: { warnings: figures.warnings },
    });
    const way = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (way !== undefined) {
      await this.exclusively('mark', async () => {
        const { id, version } = this.record();
        const input = { ...this.decisions.input(), version, stamp: figures.stamp, acknowledgeWarnings: figures.warnings.length > 0, way };
        this.tellOf(await firstValueFrom(this.api.markSent(id, input)), `${this.name()} is marked as sent.`);
      });
    }
  }

  // --- the next round, and the end -------------------------------------------------------------------------------------------------------

  /** The customer asked for something else: the next version of the price comparison, the cost sheet and the proposal. It is opened for changing. */
  protected async revise(): Promise<void> {
    if (!(await this.mayBeLost('It is lost when you make a revision.'))) {
      return;
    }

    const { number, latestRevision } = this.record();
    const next = versionName(latestRevision + 1);
    const asked = await this.confirm.askReason({
      title: `Make ${next} of ${number}?`,
      message:
        'The price comparison, the cost sheet and the proposal each get a new version that starts as a copy of the last. The cost sheet has to be approved again before the new proposal can be sent. What the customer has stays readable.',
      label: 'What did the customer ask for?',
      confirmLabel: 'Make the revision',
      maxLength: MAX_CHANGE_NOTE,
    });
    if (asked === null) {
      return;
    }

    await this.exclusively('revision', async () => {
      const { id, version } = this.record();
      const revised = await firstValueFrom(this.api.addRevision(id, version, asked.trim()));
      this.context.modal.notifySaved(revised);
      this.notifications.success(`${next} is made.`);
      if (this.viewing) {
        this.context.requestEdit();
      } else {
        this.adopt(revised);
      }
    });
  }

  /** Takes the latest revision away from all three records, while it has gone nowhere. */
  protected async removeRevision(): Promise<void> {
    const { number, latestRevision } = this.record();
    const [last, before] = [versionName(latestRevision), latestRevision === 1 ? 'the original' : versionName(latestRevision - 1)];
    const sure = await this.confirm.ask({
      title: `Remove ${last} of ${number}?`,
      message: `It has not been sent. It is taken away from the price comparison and the cost sheet as well, with everything that was changed in it, and ${before} is the latest again.`,
      confirmLabel: 'Remove',
      tone: 'danger',
    });
    if (sure) {
      await this.exclusively('remove', async () => {
        const { id, version } = this.record();
        this.tellOf(await firstValueFrom(this.api.removeRevision(id, latestRevision, version)), `${last} is removed.`);
      });
    }
  }

  protected async finalise(): Promise<void> {
    if (!(await this.mayBeLost('It is lost when you finalise the proposal.'))) {
      return;
    }

    const dialog = this.modals.open<ProposalFinaliseDialog, CustomerOrder>(ProposalFinaliseDialog, { title: `Finalise ${this.name()}`, mode: 'create', size: 'md' });
    const order = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (order !== undefined) {
      await this.exclusively('finalise', async () => {
        const { id, version, number } = this.record();
        this.tellOf(await firstValueFrom(this.api.finalise(id, { ...order, version })), `${number} is finalised.`);
      });
    }
  }

  protected async notAccept(): Promise<void> {
    if (!(await this.mayBeLost('It is lost when you go on.'))) {
      return;
    }

    const { number } = this.record();
    const reason = await this.confirm.askReason({
      title: `Mark ${number} as not accepted?`,
      message: 'The work on it ends: the price comparison, the cost sheet and the proposal are locked together. Only somebody who may reopen proposals can open them again. The reason is kept with the proposal.',
      label: 'Why was it not accepted?',
      confirmLabel: 'Not accepted',
      maxLength: MAX_PROPOSAL_REASON,
    });
    if (reason !== null) {
      await this.exclusively('not_accepted', async () => {
        const { id, version } = this.record();
        this.tellOf(await firstValueFrom(this.api.notAccept(id, version, reason.trim())), `${number} is marked as not accepted.`);
      });
    }
  }

  protected async reopen(): Promise<void> {
    const { number, status } = this.record();
    const reason = await this.confirm.askReason({
      title: `Reopen ${number}?`,
      message: `It is with the customer again, and so are its price comparison and its cost sheet: the next change is a new revision.${status === 'finalised' ? " The customer's order number and date are taken out." : ''} The reason is kept with the proposal.`,
      label: 'Why is it opened again?',
      confirmLabel: 'Reopen',
      maxLength: MAX_PROPOSAL_REASON,
    });
    if (reason !== null) {
      await this.exclusively('reopen', async () => {
        const { id, version } = this.record();
        this.tellOf(await firstValueFrom(this.api.reopen(id, version, reason.trim())), `${number} is open again.`);
      });
    }
  }

  // --- files -----------------------------------------------------------------------------------------------------------------------------

  /** Sends a file and puts it in with the latest version, at once. Why it was not taken is said where it was chosen. */
  protected readonly attach = (file: File): Promise<void> =>
    this.busyWith('files', async () => {
      const stored = await firstValueFrom(this.api.upload(file));
      this.takeFiles(await firstValueFrom(this.api.addFile(this.record().id, stored.id)));
    });

  protected async removeFile(file: ProposalFile): Promise<void> {
    const sure = await this.confirm.ask({ title: `Remove ${file.fileName}?`, message: 'It is taken out of the proposal at once.', confirmLabel: 'Remove', tone: 'danger' });
    if (sure) {
      await this.exclusively('files', async () => this.takeFiles(await firstValueFrom(this.api.removeFile(this.record().id, file.id))));
    }
  }

  /**
   * The files changed, and nothing else was asked for: what a person has typed and not saved stays on screen. The proposal counts as the one that is being changed only if nobody else changed anything in it
   * meanwhile; if somebody did, the next Save says so instead of writing over it.
   */
  private takeFiles(fresh: ProposalDetail): void {
    this.context.modal.notifySaved(fresh);
    if (!this.decisions.dirty()) {
      this.adopt(fresh);
      return;
    }
    const held = this.record();
    this.record.set({ ...held, files: fresh.files, version: decidedIn(fresh.shown) === decidedIn(held.shown) ? fresh.version : held.version });
  }

  // --- how it is done --------------------------------------------------------------------------------------------------------------------

  /** The figures it can go to the customer with; null, and what is in the way is shown, while it cannot. */
  private async ready(): Promise<ProposalFigures | null> {
    // What was said last time is an answer to what was sent then: it is asked again.
    applyServerErrors(this.form, null);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.showWhatIsWrong();
      return null;
    }
    if (!(await this.workings.settle())) {
      this.showRefusal();
      return null;
    }
    if (this.figures().problems.length > 0) {
      afterNextRender(() => this.toDo()?.nativeElement.focus(), { injector: this.injector });
      return null;
    }
    return this.figures();
  }

  /** The same, with a mail to go with it. */
  private async readyToMail(): Promise<ProposalFigures | null> {
    const figures = await this.ready();
    const missing = figures === null ? null : this.decisions.missing(this.record().number);
    if (missing !== null) {
      this.place(missing);
      return null;
    }
    return figures;
  }

  /** What was typed and not saved may go: the person said so, or there is nothing. */
  private async mayBeLost(when: string): Promise<boolean> {
    return (
      !this.decisions.dirty() ||
      this.confirm.ask({ title: this.text.discardTitle, message: `What you changed is not saved. ${when}`, confirmLabel: this.text.discard, cancelLabel: this.text.keepEditing, tone: 'danger' })
    );
  }

  /** Runs one thing with the window busy (it cannot be closed meanwhile), and gives back what it came to: nothing when something else is being done already, or when it was refused, which is then said. */
  private async exclusively<T>(action: Acting, run: () => Promise<T>): Promise<T | undefined> {
    if (this.acting() !== null) {
      return undefined;
    }

    this.problem.set([]);
    try {
      return await this.busyWith(action, run);
    } catch (error) {
      await this.refuse(ApiError.from(error));
      return undefined;
    }
  }

  private async busyWith<T>(action: Acting, run: () => Promise<T>): Promise<T> {
    this.acting.set(action);
    this.context.modal.setBusy(true);
    try {
      return await run();
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
    }
  }

  private async refuse(failure: ApiError): Promise<void> {
    const unsaved = this.decisions.dirty();
    const about = this.decisions.place(failure.fieldErrors, this.decisions.input());
    if (Object.keys(about).length > 0) {
      this.place(about);
    } else {
      this.say([proposalRefusal(failure, unsaved)]);
    }

    if (LOOK_AGAIN.has(failure.code) && this.version().isChangeable) {
      await this.workings.refresh();
    } else if (isOutOfDate(failure) && !unsaved) {
      await this.readAgain();
    }
  }

  /** Puts words beside the fields they are about, and shows the first of them on its tab. What has no field, or a field that cannot be changed, is said at the top. */
  private place(about: Readonly<Record<string, readonly string[]>>): void {
    const words = this.mailEditable() ? applyServerErrors(this.form, about) : Object.values(about).flat();
    if (words.length > 0) {
      this.say(words);
    } else {
      this.showWhatIsWrong();
    }
  }

  private say(words: readonly string[]): void {
    this.problem.set(words);
    this.showRefusal();
  }

  /** Shows the proposal as the server says it is now. */
  private async readAgain(): Promise<void> {
    try {
      const fresh = await firstValueFrom(this.api.get(this.record().id));
      this.adopt(fresh);
      this.context.modal.notifySaved(fresh);
    } catch {
      // What was said is true all the same; it is read again the next time it is opened.
    }
  }

  /** The first field with something wrong gets the focus, and the tab it is on is shown. */
  private showWhatIsWrong(): void {
    afterNextRender(() => void focusFirstInvalid(this.host.nativeElement), { injector: this.injector });
  }

  /** The buttons are at the foot of the window and a refusal is said at its top: it is brought into view. (It is announced by itself.) */
  private showRefusal(): void {
    afterNextRender(() => this.refusal()?.nativeElement.scrollIntoView?.({ block: 'nearest' }), { injector: this.injector });
  }
}
