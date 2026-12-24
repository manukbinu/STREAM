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
  RecordLink,
  StatusBadge,
  Textarea,
  UI_TEXT,
  applyServerErrors,
  focusFirstInvalid,
  injectRecordModal,
  provideValidationMessages,
  type FormSaveResult,
} from '@erp/ui';
import { firstValueFrom, lastValueFrom } from 'rxjs';
import { CostSheetOpener } from '../cost-sheets/cost-sheet-opener';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { rateWords } from '../record-parts/exchange-rates';
import { LiveFigures } from '../record-parts/live-figures';
import { RecordChain, stepOf, type RecordKind } from '../record-parts/record-chain';
import { VersionChoice, versionsToLookAt } from '../record-parts/version-choice';
import { moment } from '../supplier-quotations/quotation-models';
import { COMPARISON_MESSAGES, ComparisonDecisions, placeRefusals } from './comparison-decisions';
import { MAX_COMPARISON_REMARKS, comparisonStatus, countWords, quotedCurrencies, totalWords, type ComparisonDetail, type ComparisonFigures, type ComparisonItem } from './comparison-models';
import { ComparisonQuantityDialog, type ComparisonQuantity, type ComparisonQuantityData } from './comparison-quantity-dialog';
import { ComparisonRates } from './comparison-rates';
import { ComparisonSuppliers } from './comparison-suppliers';
import { ComparisonTable } from './comparison-table';
import { NEEDS_ACKNOWLEDGEMENT, NOT_READY, PRICES_CHANGED, comparisonRefusal, isOutOfDate } from './comparison-words';
import { ComparisonsApi } from './comparisons-api';

/** What the window is doing for the person, while it does it: one thing at a time. */
type Acting = 'complete' | 'change' | 'rates' | 'cost' | 'version';

/** The refusals after which the figures are asked for again: they are no longer the ones the person was looking at. */
const LOOK_AGAIN: ReadonlySet<string> = new Set([PRICES_CHANGED, NEEDS_ACKNOWLEDGEMENT, NOT_READY]);

/**
 * The suppliers' prices for an RFQ side by side, in the whole window (docs/adr/0069). A draft follows the quotations: the lowest price is selected for every item until a person chooses another
 * supplier, which needs a reason, or says that nobody quotes the item or that it is left out. Whatever is decided is worked out by the server a moment later, and saved with Save.
 *
 * Complete settles every item and keeps every supplier's offer as it stands. It sends what the person was looking at: if a price has changed meanwhile nothing is completed, and the new prices are
 * shown. What is unusual about the selected prices is asked about first. A completed comparison is looked at; Change again makes it a draft with everything that was decided, and Prepare cost sheet
 * goes on with it. A revision of the proposal makes a new version of the comparison too: the ones before stay to be looked at.
 */
@Component({
  selector: 'erp-comparison-form',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    Card,
    ComparisonRates,
    ComparisonSuppliers,
    ComparisonTable,
    DescriptionItem,
    DescriptionList,
    ExportMenu,
    FormModal,
    RecordChain,
    RecordLink,
    StatusBadge,
    Textarea,
    VersionChoice,
  ],
  providers: [provideValidationMessages(COMPARISON_MESSAGES)],
  templateUrl: './comparison-form.html',
  styleUrl: './comparison-form.scss',
})
export class ComparisonForm {
  private readonly api = inject(ComparisonsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly confirm = inject(ConfirmService);
  private readonly modals = inject(ModalService);
  private readonly text = inject(UI_TEXT);
  private readonly costSheets = inject(CostSheetOpener);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly context = injectRecordModal<ComparisonDetail, ComparisonDetail>();
  protected readonly rights = OPERATIONS_PERMISSIONS.priceComparison;
  protected readonly maxRemarks = MAX_COMPARISON_REMARKS;

  /** The comparison as the server last said it. One is never made in this window (that is `ComparisonAddDialog`), so there always is one. */
  protected readonly record = signal(this.context.record as ComparisonDetail);
  private readonly viewing = this.context.mode === 'view';

  protected readonly decisions = new ComparisonDecisions();
  protected readonly form = this.decisions.form;
  protected readonly workings = new LiveFigures(this.decisions, (input) => this.api.preview(this.record().id, input));
  protected readonly figures = this.workings.figures;

  protected readonly acting = signal<Acting | null>(null);
  /** What the last thing the person asked for was refused with, in words. */
  protected readonly problem = signal<readonly string[]>([]);
  protected readonly notWorkedOut = computed(() => {
    const failure = this.workings.failure();
    return failure === null ? null : comparisonRefusal(failure, true);
  });
  private readonly refusal = viewChild('refusal', { read: ElementRef<HTMLElement> });
  private readonly toDo = viewChild<ElementRef<HTMLElement>>('toDo');

  // --- what the person may do ------------------------------------------------------------------------------------------------------------

  protected readonly isDraft = computed(() => this.record().status === 'draft');
  protected readonly mayEdit = computed(() => !this.record().isDeleted && this.permissions.can(this.rights.edit));
  protected readonly editable = computed(() => !this.viewing && this.mayEdit() && this.isDraft());
  protected readonly isLatest = computed(() => this.record().revision === (this.record().latestRevision ?? this.record().revision));
  protected readonly canChangeAgain = computed(() => this.mayEdit() && this.isLatest() && this.record().status === 'completed');
  /** Its prices are settled, and nobody has made the cost sheet yet. (The way to one that is there is at the top of the window.) */
  protected readonly canPrepare = computed(
    () => !this.record().isDeleted && this.isLatest() && this.record().status === 'completed' && this.permissions.can(OPERATIONS_PERMISSIONS.costSheet.create) && !this.isInChain('cost_sheet'),
  );
  /** Why nothing can be changed, in a window that was opened for editing. */
  protected readonly notice = computed(() => {
    const { status, isDeleted } = this.record();
    if (status === 'finalised' || status === 'not_accepted') {
      return `${status === 'finalised' ? 'The proposal is finalised' : 'The customer did not accept the proposal'}, so this price comparison is locked.`;
    }
    if (!this.isLatest()) {
      return 'There is a later version, so this one is only kept to be looked at.';
    }
    return this.viewing || this.editable()
      ? null
      : isDeleted
        ? 'This price comparison is deleted, so it cannot be changed.'
        : !this.mayEdit()
          ? 'You can look at this price comparison. You may not change it.'
          : 'This price comparison is completed, so it stays as it is. Choose Change again to change it.';
  });
  /** Another page can be gone to, and a file made, without leaving anything out. (A window that is opened from the address closes with its page, without asking.) */
  protected readonly linked = computed(() => !this.decisions.dirty() && this.acting() === null);
  protected readonly rfqLinked = computed(() => this.linked() && this.permissions.can(OPERATIONS_PERMISSIONS.rfq.view));
  protected readonly quotationsLinked = computed(() => this.linked() && this.permissions.can(OPERATIONS_PERMISSIONS.supplierQuotation.view));

  // --- what it says ---------------------------------------------------------------------------------------------------------------------

  protected readonly status = computed(() => comparisonStatus(this.record()));
  protected readonly address = computed(() => `${this.api.address()}/${this.record().id}`);
  /** A file is made of the version that is shown. */
  protected readonly fileOf = computed(() => (this.isLatest() ? {} : { revision: this.record().revision }));
  protected readonly versions = computed(() => versionsToLookAt(this.record().versions, 'Completed'));
  protected readonly made = computed(() => `${moment(this.record().createdAt)}, by ${this.record().createdByName}`);
  protected readonly completed = computed(() => {
    const { completedAt, completedByName } = this.record();
    return completedAt === null ? null : `${moment(completedAt)}${completedByName === null ? '' : `, by ${completedByName}`}`;
  });
  /** "AED, EUR and USD": what there is to choose from, while the currency of the comparison is still to be chosen. */
  protected readonly quotedIn = computed(() => new Intl.ListFormat('en-GB', { type: 'conjunction' }).format(quotedCurrencies(this.figures())));
  protected readonly rates = computed(() => this.figures().rates.flatMap((rate) => rateWords(rate, this.figures().currency) ?? []));
  /** What a person who cannot see the table is told when a choice has changed the figures. */
  protected readonly told = computed(() => {
    const { selectedTotal, offeredCount, itemCount } = this.figures();
    return !this.editable() || selectedTotal === null ? '' : `Selected: ${totalWords(selectedTotal, this.figures())} for ${countWords(offeredCount, itemCount)} items.`;
  });

  constructor() {
    this.workings.start(this.record());
  }

  /** The way from the RFQ on shows this record: what is on it is not said a second time. */
  protected isInChain(kind: RecordKind): boolean {
    return stepOf(this.record().chain, kind) !== null;
  }

  /** What the server answered is what the window shows from now on. */
  private adopt(comparison: ComparisonDetail): void {
    this.record.set(comparison);
    this.workings.start(comparison);
  }

  // --- saving ---------------------------------------------------------------------------------------------------------------------------

  protected readonly save = async (): Promise<FormSaveResult<ComparisonDetail>> => {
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
    return saved.fieldErrors === undefined ? saved : { ...saved, fieldErrors: placeRefusals(saved.fieldErrors, input, this.figures().items) };
  };

  // --- what the buttons do ---------------------------------------------------------------------------------------------------------------

  /** Completes the comparison with what is on screen, after a yes to whatever is pointed out about it. */
  protected async complete(): Promise<void> {
    const figures = await this.exclusively('complete', () => this.ready());
    if (figures === undefined || figures === null) {
      return;
    }

    const { number, id, version } = this.record();
    const acknowledged =
      figures.toConfirm.length > 0 &&
      (await this.confirm.ask({
        title: `Complete ${number}?`,
        message: 'Look at this first:',
        points: figures.toConfirm.map((note) => note.message),
        confirmLabel: 'Complete',
        cancelLabel: 'Not yet',
      }));
    if (figures.toConfirm.length > 0 && !acknowledged) {
      return;
    }

    await this.exclusively('complete', async () => {
      const completed = await firstValueFrom(this.api.complete(id, { ...this.decisions.input(), version, stamp: figures.stamp, acknowledged }));
      this.adopt(completed);
      this.context.modal.notifySaved(completed);
      this.notifications.success(`${number} is completed.`);
    });
  }

  /** The figures the comparison can be completed with; null, and what is in the way is shown, while it cannot be. */
  private async ready(): Promise<ComparisonFigures | null> {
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

  /** Makes a completed comparison a draft again. One that was only looked at is opened for changing then. */
  protected async changeAgain(): Promise<void> {
    const { number, id } = this.record();
    const change = await this.confirm.ask({
      title: `Change ${number} again?`,
      message: 'It becomes a draft with everything that was decided. Its prices are then what the suppliers quote now, until it is completed again.',
      confirmLabel: 'Change again',
    });
    if (!change) {
      return;
    }

    await this.exclusively('change', async () => {
      const draft = await firstValueFrom(this.api.changeAgain(id));
      this.context.modal.notifySaved(draft);
      this.notifications.success(`${number} is a draft again.`);
      if (this.viewing) {
        this.context.requestEdit();
      } else {
        this.adopt(draft);
      }
    });
  }

  /** Makes the cost sheet of the RFQ, whose costs are the prices that were selected here, and goes to it. */
  protected async prepareCostSheet(): Promise<void> {
    await this.exclusively('cost', async () => {
      const why = await this.costSheets.prepare(this.record().rfqId);
      if (why !== null) {
        this.problem.set([why]);
        this.showRefusal();
      }
    });
  }

  /** Another version is asked for. What was decided in this one and not saved would be lost, so that is asked about first. */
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

  protected async changeQuantity(item: ComparisonItem): Promise<void> {
    const dialog = this.modals.open<ComparisonQuantityDialog, ComparisonQuantity, ComparisonQuantityData>(ComparisonQuantityDialog, {
      title: `Quantity of item ${item.number}`,
      mode: 'edit',
      size: 'md',
      data: { item },
    });
    const changed = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (changed !== undefined) {
      this.decisions.changeQuantity(item, changed.quantity, changed.unitId);
    }
  }

  /** Runs one thing with the window busy (it cannot be closed meanwhile), and gives back what it came to: nothing when something else is being done already, or when it was refused, which is then said. */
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
    const unsaved = this.decisions.dirty();
    this.problem.set([comparisonRefusal(failure, unsaved)]);
    this.showRefusal();
    if (LOOK_AGAIN.has(failure.code)) {
      await this.workings.refresh();
    } else if (isOutOfDate(failure) && !unsaved) {
      await this.readAgain();
    }
  }

  /** Shows the comparison as the server says it is now. */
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
