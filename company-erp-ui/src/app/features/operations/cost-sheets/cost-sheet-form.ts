import { Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { ApiError } from '@erp/core';
import { saveRecord } from '@erp/core/records';
import {
  Alert,
  Button,
  Card,
  ConfirmService,
  DescriptionItem,
  DescriptionList,
  ExportMenu,
  FormModal,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  StatusBadge,
  TextInput,
  Textarea,
  UI_TEXT,
  applyServerErrors,
  focusFirstInvalid,
  injectRecordModal,
  provideValidationMessages,
  type FormSaveResult,
} from '@erp/ui';
import { firstValueFrom, lastValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { countWords, totalWords } from '../price-comparisons/comparison-models';
import { ProposalOpener } from '../proposals/proposal-opener';
import { ExchangeRates } from '../record-parts/exchange-rate-fields';
import { rateWords } from '../record-parts/exchange-rates';
import { LiveFigures } from '../record-parts/live-figures';
import { RecordChain, stepOf, type RecordKind } from '../record-parts/record-chain';
import { VersionChoice, versionsToLookAt } from '../record-parts/version-choice';
import { moment } from '../supplier-quotations/quotation-models';
import { ChargeFields } from './charge-fields';
import { ChargeList } from './charge-list';
import { injectChargeTypes, type OfferedChargeTypes } from './charge-type-choices';
import { COST_MESSAGES, CostDecisions, type ItemTerms } from './cost-decisions';
import { CostItemDialog, type CostItemData } from './cost-item-dialog';
import { MAX_COST_REMARKS, MAX_RETURN_REASON, costSheetStatus, percentWords, type CostFigures, type CostItem, type CostSheetDetail } from './cost-sheet-models';
import { COSTS_CHANGED, NOT_READY, approvalNote, costSheetRefusal, isOutOfDate } from './cost-sheet-words';
import { CostSheetsApi } from './cost-sheets-api';
import { CostTable } from './cost-table';

/** What the window is doing for the person, while it does it: one thing at a time. */
type Acting = 'submit' | 'approve' | 'return' | 'change' | 'rates' | 'proposal' | 'version';

/** The refusals after which the figures are asked for again: they are no longer the ones the person was looking at. */
const LOOK_AGAIN: ReadonlySet<string> = new Set([COSTS_CHANGED, NOT_READY]);

/**
 * What the customer is asked for the items of an RFQ, in the whole window (docs/adr/0070): the prices of the suppliers that were selected in the price comparison, the charges for the whole RFQ or
 * for single items, and the profit. Whatever is entered is worked out by the server a moment later, and saved with Save.
 *
 * Submit hands it to the people who approve cost sheets, with the figures the person was looking at: if the comparison says anything else meanwhile, nothing is submitted and the new costs are
 * shown. Then it is only looked at. An approver accepts it or returns it with a reason; Change again makes it a draft with everything that was entered, which needs approval again. Once the proposal that is
 * made of it has gone to the customer, only a revision of the proposal can change it: the versions before stay to be looked at.
 */
@Component({
  selector: 'erp-cost-sheet-form',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    Card,
    ChargeFields,
    ChargeList,
    CostTable,
    DescriptionItem,
    DescriptionList,
    ExchangeRates,
    ExportMenu,
    FormModal,
    RecordChain,
    StatusBadge,
    TextInput,
    Textarea,
    VersionChoice,
  ],
  providers: [provideValidationMessages(COST_MESSAGES)],
  templateUrl: './cost-sheet-form.html',
  styleUrl: './cost-sheet-form.scss',
})
export class CostSheetForm {
  private readonly api = inject(CostSheetsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly modals = inject(ModalService);
  private readonly proposals = inject(ProposalOpener);
  private readonly text = inject(UI_TEXT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly context = injectRecordModal<CostSheetDetail, CostSheetDetail>();
  protected readonly rights = OPERATIONS_PERMISSIONS.costSheet;
  protected readonly maxRemarks = MAX_COST_REMARKS;

  /** The cost sheet as the server last said it. One is never made in this window (that is `CostSheetAddDialog`), so there always is one. */
  protected readonly record = signal(this.context.record as CostSheetDetail);
  private readonly viewing = this.context.mode === 'view';

  protected readonly decisions = new CostDecisions();
  protected readonly form = this.decisions.form;
  protected readonly workings = new LiveFigures(this.decisions, (input) => this.api.preview(this.record().id, input));
  protected readonly figures = this.workings.figures;
  /** Nobody chooses one in a window that is only looked at. */
  protected readonly chargeTypes = this.viewing ? signal<OfferedChargeTypes>({ types: [], failed: false }) : injectChargeTypes();

  protected readonly acting = signal<Acting | null>(null);
  /** What the last thing the person asked for was refused with, in words. */
  protected readonly problem = signal<readonly string[]>([]);
  protected readonly notWorkedOut = computed<readonly string[]>(() => {
    const refused = this.workings.refused();
    return refused === null ? [] : this.wordsOf(refused.failure, refused.sent);
  });
  private readonly refusal = viewChild('refusal', { read: ElementRef<HTMLElement> });
  private readonly toDo = viewChild<ElementRef<HTMLElement>>('toDo');

  // --- what the person may do ------------------------------------------------------------------------------------------------------------

  protected readonly isChangeable = computed(() => this.record().isChangeable);
  protected readonly isLatest = computed(() => this.record().revision === (this.record().latestRevision ?? this.record().revision));
  /** The customer has its prices, as far as the person may know: they are changed with a revision of the proposal. */
  private readonly isWithCustomer = computed(() => stepOf(this.record().chain, 'proposal')?.status === 'sent');
  protected readonly mayEdit = computed(() => !this.record().isDeleted && this.permissions.can(this.rights.edit));
  protected readonly editable = computed(() => !this.viewing && this.mayEdit() && this.isChangeable());
  protected readonly canChangeAgain = computed(
    () => this.mayEdit() && this.isLatest() && !this.isWithCustomer() && (this.record().status === 'submitted' || this.record().status === 'approved'),
  );
  /** Its prices are approved, and nobody has made the proposal yet. (The way to one that is there is at the top of the window.) */
  protected readonly canPrepare = computed(
    () => !this.record().isDeleted && this.isLatest() && this.record().status === 'approved' && this.permissions.can(OPERATIONS_PERMISSIONS.proposal.create) && !this.isInChain('proposal'),
  );
  /** It is waiting, and the person is in the role that approves it: the server says so. */
  protected readonly canDecide = computed(() => this.record().canApprove && this.record().status === 'submitted' && !this.record().isDeleted);
  /** Why the person cannot change anything, in a window that was opened for editing. */
  protected readonly notice = computed(() =>
    this.viewing || this.mayEdit()
      ? null
      : this.record().isDeleted
        ? 'This cost sheet is deleted, so it cannot be changed.'
        : 'You can look at this cost sheet. You may not change it.',
  );
  /** Another page can be gone to, and a file made, without leaving anything out. (A window that is opened from the address closes with its page, without asking.) */
  protected readonly linked = computed(() => !this.decisions.dirty() && this.acting() === null);

  // --- what it says ---------------------------------------------------------------------------------------------------------------------

  protected readonly status = computed(() => costSheetStatus(this.record()));
  /** Where it stands in the approval; and what to do about that, in a window that was opened for editing. */
  protected readonly approval = computed(() => {
    const note = approvalNote(this.record());
    const next = !this.isLatest()
      ? 'There is a later version, so this one is only kept to be looked at.'
      : this.record().status === 'approved' && this.isWithCustomer()
        ? 'Its proposal has gone to the customer. Start a new revision of the proposal to change it.'
        : !this.viewing && this.canChangeAgain()
          ? 'Choose Change again to change it.'
          : null;
    return note === null || next === null ? note : { ...note, words: `${note.words} ${next}` };
  });
  protected readonly address = computed(() => `${this.api.address()}/${this.record().id}`);
  /** A file is made of the version that is shown. */
  protected readonly fileOf = computed(() => (this.isLatest() ? {} : { revision: this.record().revision }));
  protected readonly versions = computed(() => versionsToLookAt(this.record().versions, 'Approved'));
  protected readonly made = computed(() => `${moment(this.record().createdAt)}, by ${this.record().createdByName}`);
  /** Who handed in what was approved: the sentence about the approval says who approved it. */
  protected readonly submitted = computed(() => {
    const { status, submittedAt, submittedByName } = this.record();
    return status !== 'approved' || submittedAt === null ? null : `${moment(submittedAt)}${submittedByName === null ? '' : `, by ${submittedByName}`}`;
  });
  protected readonly profit = computed(() => {
    const { profitPercent } = this.figures();
    return profitPercent === null ? 'Not entered yet' : `${percentWords(profitPercent)} of cost and charges`;
  });
  protected readonly rates = computed(() => this.figures().rates.flatMap((rate) => rateWords(rate, this.figures().currency) ?? []));
  /** What a person who cannot see the table is told when something they entered has changed the figures. */
  protected readonly told = computed(() => {
    const { total, offeredCount, itemCount } = this.figures();
    return !this.editable() || total === null ? '' : `Total: ${totalWords(total, this.figures())} for ${countWords(offeredCount, itemCount)} items.`;
  });

  constructor() {
    this.workings.start(this.record());
  }

  /** The way from the RFQ to this sheet shows this record: what is on it is not said a second time. */
  protected isInChain(kind: RecordKind): boolean {
    return stepOf(this.record().chain, kind) !== null;
  }

  /** What the server answered is what the window shows from now on. */
  private adopt(sheet: CostSheetDetail): void {
    this.record.set(sheet);
    this.workings.start(sheet);
  }

  // --- saving ---------------------------------------------------------------------------------------------------------------------------

  protected readonly save = async (): Promise<FormSaveResult<CostSheetDetail>> => {
    const record = this.record();
    if (!this.decisions.dirty() || !this.editable()) {
      // Nothing was changed, or nothing can be: there is nothing to send, and Save closes the window as it always does.
      return { ok: true, value: record };
    }

    const input = this.decisions.input();
    const saved = await saveRecord(this.api.update(record.id, { ...input, version: record.version }));
    if (saved.ok) {
      this.notifications.success(`${record.number} saved.`);
      return saved;
    }
    return saved.fieldErrors === undefined ? saved : { ...saved, fieldErrors: this.decisions.place(saved.fieldErrors, input, this.figures().items) };
  };

  // --- what the buttons do ---------------------------------------------------------------------------------------------------------------

  /** Hands the sheet, with what is on screen, to the people who approve it. */
  protected async submit(): Promise<void> {
    await this.exclusively('submit', async () => {
      const figures = await this.ready();
      if (figures !== null) {
        const { id, version } = this.record();
        this.tellOf(await firstValueFrom(this.api.submit(id, { ...this.decisions.input(), version, stamp: figures.stamp })), 'is submitted for approval');
      }
    });
  }

  protected async approve(): Promise<void> {
    await this.exclusively('approve', async () => {
      const { id, version } = this.record();
      this.tellOf(await firstValueFrom(this.api.approve(id, version)), 'is approved');
    });
  }

  protected async sendBack(): Promise<void> {
    const { number, id, version } = this.record();
    const reason = await this.confirm.askReason({
      title: `Return ${number}?`,
      message: 'It goes back to the person who submitted it, who can change it and submit it again. The reason is kept with the cost sheet.',
      label: 'Why is it going back?',
      confirmLabel: 'Return',
      maxLength: MAX_RETURN_REASON,
    });
    if (reason !== null) {
      await this.exclusively('return', async () => this.tellOf(await firstValueFrom(this.api.sendBack(id, version, reason.trim())), 'is returned'));
    }
  }

  /** Makes a submitted or approved sheet a draft again. One that was only looked at is opened for changing then. */
  protected async changeAgain(): Promise<void> {
    const { number, id, version, status } = this.record();
    const change = await this.confirm.ask({
      title: `Change ${number} again?`,
      message: `${status === 'approved' ? 'It is approved.' : 'It is waiting for approval.'} It becomes a draft with everything that was entered, and has to be submitted and approved again.`,
      confirmLabel: 'Change again',
    });
    if (!change) {
      return;
    }

    await this.exclusively('change', async () => {
      const draft = await firstValueFrom(this.api.changeAgain(id, version));
      this.context.modal.notifySaved(draft);
      this.notifications.success(`${number} is a draft again.`);
      if (this.viewing) {
        this.context.requestEdit();
      } else {
        this.adopt(draft);
      }
    });
  }

  /** Makes the proposal of the RFQ, whose prices are the ones that were approved here, and goes to it. */
  protected async prepareProposal(): Promise<void> {
    await this.exclusively('proposal', async () => {
      const why = await this.proposals.prepare(this.record().rfqId);
      if (why !== null) {
        this.problem.set([why]);
        this.showRefusal();
      }
    });
  }

  /** Another version is asked for. What was typed for this one and not saved would be lost, so that is asked about first. */
  protected async look(revision: number): Promise<void> {
    const mayGo =
      !this.decisions.dirty() ||
      (await this.confirm.ask({
        title: this.text.discardTitle,
        message: 'What you changed is not saved. It is lost when you look at another version.',
        confirmLabel: this.text.discard,
        cancelLabel: this.text.keepEditing,
        tone: 'danger',
      }));
    if (mayGo) {
      await this.exclusively('version', async () => this.adopt(await firstValueFrom(this.api.get(this.record().id, revision))));
    }
  }

  /** Takes the day's rate for every currency, as the source says it now and not as it was when the window was opened. */
  protected async useTodaysRates(): Promise<void> {
    await this.exclusively('rates', async () => {
      await this.workings.refresh();
      if (this.workings.failure() === null && !this.decisions.useTodaysRates(this.figures().rates)) {
        this.problem.set(["Today's rates could not be read, so the rates stay as they are. Type them, or try again later."]);
        this.showRefusal();
      }
    });
  }

  /** Opens the charges and the profit of one item: to set them, or, in a sheet that is only looked at, to see what they are. */
  protected async openItem(item: CostItem): Promise<void> {
    const dialog = this.modals.open<CostItemDialog, ItemTerms, CostItemData>(CostItemDialog, {
      title: `Charges and profit of item ${item.number}`,
      mode: this.editable() ? 'edit' : 'view',
      size: 'xl',
      data: { item, terms: this.decisions.termsOf(item), sheet: this.figures(), chargeTypes: this.chargeTypes },
    });
    const terms = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (terms !== undefined) {
      this.decisions.setTerms(item, terms);
    }
  }

  /** The figures the sheet can be submitted with; null, and what is in the way is shown, while it cannot be. */
  private async ready(): Promise<CostFigures | null> {
    // What was said last time is an answer to what was sent then: it is asked again.
    applyServerErrors(this.form, null);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      afterNextRender(() => void focusFirstInvalid(this.host.nativeElement), { injector: this.injector });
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

  /** Shows the sheet as it is after something was done with it, says so, and has the list behind the window read it again. */
  private tellOf(sheet: CostSheetDetail, what: string): void {
    this.adopt(sheet);
    this.context.modal.notifySaved(sheet);
    this.notifications.success(`${sheet.number} ${what}.`);
  }

  /** Runs one thing with the window busy (it cannot be closed meanwhile): nothing when something else is being done already. What it was refused with is said. */
  private async exclusively(action: Acting, run: () => Promise<void>): Promise<void> {
    if (this.acting() !== null) {
      return;
    }

    this.acting.set(action);
    this.context.modal.setBusy(true);
    this.problem.set([]);
    try {
      await run();
    } catch (error) {
      await this.refuse(ApiError.from(error));
    } finally {
      this.acting.set(null);
      this.context.modal.setBusy(false);
    }
  }

  private async refuse(failure: ApiError): Promise<void> {
    const unsaved = this.decisions.dirty();
    this.problem.set(this.wordsOf(failure, this.decisions.input()));
    this.showRefusal();
    if (LOOK_AGAIN.has(failure.code)) {
      await this.workings.refresh();
    } else if (isOutOfDate(failure) && !unsaved) {
      await this.readAgain();
    }
  }

  /** A refusal in words: about what was sent when it says so, and else as a whole. */
  private wordsOf(failure: ApiError, sent: ReturnType<CostDecisions['input']>): readonly string[] {
    const about = this.decisions.sentences(failure.fieldErrors, sent, this.figures().items);
    return about.length > 0 ? about : [costSheetRefusal(failure, this.decisions.dirty())];
  }

  /** Shows the cost sheet as the server says it is now. */
  private async readAgain(): Promise<void> {
    try {
      const fresh = await firstValueFrom(this.api.get(this.record().id));
      this.adopt(fresh);
      this.context.modal.notifySaved(fresh);
    } catch {
      // What was said is true all the same; it is read again the next time it is opened.
    }
  }

  /** The buttons are at the foot of the window and a refusal is said at its top: it is brought into view. (It is announced by itself.) */
  private showRefusal(): void {
    afterNextRender(() => this.refusal()?.nativeElement.scrollIntoView?.({ block: 'nearest' }), { injector: this.injector });
  }
}
