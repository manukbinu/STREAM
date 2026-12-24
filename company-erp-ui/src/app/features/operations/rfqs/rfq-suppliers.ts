import { Component, ElementRef, Injector, afterNextRender, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidatorFn } from '@angular/forms';
import { ApiError, FileDownloads } from '@erp/core';
import {
  Alert,
  Button,
  Card,
  ConfirmService,
  DataCell,
  DataColumn,
  DataTable,
  DatePicker,
  EmptyState,
  FormGrid,
  FormSpan,
  ModalRef,
  NotificationService,
  PERMISSION_CHECKER,
  Skeleton,
  StatusBadge,
  TextInput,
  Textarea,
  UI_TEXT,
  applyServerErrors,
  focusFirstInvalid,
  provideLiveControls,
  provideValidationMessages,
} from '@erp/ui';
import { firstValueFrom, map, startWith } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ComparisonOpener } from '../price-comparisons/comparison-opener';
import { joinNames, sentence } from '../record-parts/supplier-name';
import {
  askedLineIds,
  canSendNow,
  draftOf,
  holdsRfqNumber,
  isLocked,
  planInputOf,
  planSupplierLabel,
  sameDraft,
  suppliersAsked,
  uncoveredWords,
  type EnquirySender,
  type EnquirySupplierPlan,
  type PlanDraft,
  type RfqEnquiryPlan,
  type SupplierDraft,
} from './rfq-enquiry-models';
import { NEEDS_ACKNOWLEDGEMENT, NOT_TRIED_WORDS, enquiryFailure, mayHaveGone } from './rfq-enquiry-words';
import { OWN_BODY_MAX, OWN_SUBJECT_MAX, RfqSupplierCard, type CardFailure, type SupplierGroup } from './rfq-supplier-card';
import { RfqsApi } from './rfqs-api';

/** What the tab needs to know of the RFQ whose suppliers it shows. */
export interface RfqIdentity {
  readonly id: number;
  readonly number: string;
}

type Status = 'idle' | 'loading' | 'ready' | 'error';

/** What the tab is doing for the person, while it does it: one thing at a time. */
type Working = { readonly kind: 'save' | 'all' | 'compare' } | { readonly kind: 'preview' | 'send'; readonly code: string };

/** One line of the account of "Send to all that are ready": where each supplier stands. */
export interface BulkRow {
  readonly code: string;
  /** How the supplier is called: its ID and name. */
  readonly name: string;
  readonly state: 'waiting' | 'sending' | 'sent' | 'unknown' | 'failed' | 'skipped';
  readonly text: string;
}

const BULK_TONES: Readonly<Record<BulkRow['state'], 'neutral' | 'warning' | 'success' | 'danger'>> = {
  waiting: 'neutral',
  sending: 'warning',
  sent: 'success',
  unknown: 'warning',
  failed: 'danger',
  skipped: 'neutral',
};

const BULK_LABELS: Readonly<Record<BulkRow['state'], string>> = { waiting: 'Waiting', sending: 'Sending', sent: 'Sent', unknown: 'Not known yet', failed: 'Failed', skipped: 'Not sent' };

/** The key of what went wrong with the plan itself, and not with one supplier. */
const PLAN = 'plan';

/** The subject of the RFQ holds its number: a supplier's reply is found by it. */
const subjectHoldsNumber =
  (number: () => string): ValidatorFn =>
  (control: AbstractControl) => {
    const text = String(control.value ?? '').trim();
    return text === '' || holdsRfqNumber(text, number()) ? null : { rfqNumber: number() };
  };

/** The words of one supplier are required, and the subject holds the number, while the supplier has words of its own. */
const ownWords =
  (own: FormControl<boolean>, number: (() => string) | null): ValidatorFn =>
  (control: AbstractControl) => {
    if (!own.value) {
      return null;
    }
    const text = String(control.value ?? '').trim();
    if (text === '') {
      return { required: true };
    }
    return number === null || holdsRfqNumber(text, number()) ? null : { rfqNumber: number() };
  };

/**
 * The Suppliers tab of an approved RFQ: who it is asked of, in what words, and what has gone. It shows what the server plans (`GET .../enquiries`): the
 * words every supplier is told and the day to reply by, then a card for each supplier, by its ID and name, with the lines it is asked about, and
 * the lines nobody can be asked about. It is asked for the first time the tab is shown.
 *
 *  - **Saving** sends the whole decision, as the server wants it: the words, the day, and the suppliers with their lines. Whatever a button needs saved is
 *    saved first (the sheet of a supplier, Send), so nothing is made from what the person has not decided.
 *  - **Send** asks first, saves, and sends from the company's mailbox (docs/adr/0066), whoever presses it. A customer named in the words is shown, and sent only
 *    once the person has confirmed it. **Send to all that are ready** sends one after another and says how each went; a supplier that names the customer is left
 *    for the person to send on its own, and a run stops when the mailbox cannot send.
 *  - **Everything waits** while one thing is being done, and is switched off for a person who may not change the plan. A mailbox that cannot send stops Send and
 *    says why; it does not stop the person deciding.
 *  - What the server refuses is said in words, beside the field or on the card it is about; a refusal that means the tab is out of date reads it again.
 */
@Component({
  selector: 'erp-rfq-suppliers',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    Card,
    DataCell,
    DataColumn,
    DataTable,
    DatePicker,
    EmptyState,
    FormGrid,
    FormSpan,
    RfqSupplierCard,
    Skeleton,
    StatusBadge,
    TextInput,
    Textarea,
  ],
  providers: [
    // The tab is a place to work, though the window around it may only be showing the RFQ (a view): its fields are live there, unless the person may not change it.
    provideLiveControls(),
    provideValidationMessages({ rfqNumber: (error) => `The subject must contain the RFQ number ${String(error)}, so that the replies can be found.` }),
  ],
  templateUrl: './rfq-suppliers.html',
  styleUrl: './rfq-suppliers.scss',
  // Enter in a line of text anywhere in the tab, the cards included, is for the tab and not for the window round it.
  host: { '(keydown.enter)': 'keepEnter($event)' },
})
export class RfqSuppliers {
  private readonly api = inject(RfqsApi);
  private readonly downloads = inject(FileDownloads);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly comparisons = inject(ComparisonOpener);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly uiText = inject(UI_TEXT);
  /** The window the tab is in, which knows whether anything in it is unsaved. */
  private readonly window = inject(ModalRef, { optional: true });
  /** The person may see the prices side by side: the way there is beside the suppliers. */
  protected readonly comparable = inject(PERMISSION_CHECKER).can(OPERATIONS_PERMISSIONS.priceComparison.view);

  /** The RFQ whose suppliers these are. */
  readonly rfq = input.required<RfqIdentity>();
  /** The tab is the one that is shown: the plan is asked for the first time it is, and not before. */
  readonly active = input(false);

  /** The server's answer to something done here: the RFQ may have moved on (the first enquiry that goes makes it sent). */
  readonly planChanged = output<RfqEnquiryPlan>();
  /** Something was decided here and not saved, or no longer is. */
  readonly dirtyChange = output<boolean>();

  protected readonly subjectMax = OWN_SUBJECT_MAX;
  protected readonly bodyMax = OWN_BODY_MAX;

  protected readonly status = signal<Status>('idle');
  protected readonly loadFailure = signal('');
  protected readonly plan = signal<RfqEnquiryPlan | null>(null);
  /** The mailbox enquiries leave from, the company's own: whether it can send, and why not. */
  protected readonly sender = signal<EnquirySender | null>(null);
  /** It could not be looked at: that does not stop anything, the server judges when something is sent. */
  protected readonly senderProblem = signal<string | null>(null);
  protected readonly working = signal<Working | null>(null);
  /** What the last thing asked for was refused with, by supplier code (or `plan`). */
  protected readonly failures = signal<Readonly<Record<string, CardFailure>>>({});
  protected readonly bulk = signal<readonly BulkRow[]>([]);

  protected readonly form = new FormGroup({
    subject: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(OWN_SUBJECT_MAX), subjectHoldsNumber(() => this.rfq().number)] }),
    body: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(OWN_BODY_MAX)] }),
    replyBy: new FormControl<string | null>(null),
    suppliers: new FormArray<SupplierGroup>([]),
  });
  private readonly values = toSignal(
    this.form.valueChanges.pipe(
      map(() => this.form.getRawValue()),
      startWith(this.form.getRawValue()),
    ),
    { requireSync: true },
  );
  /** What the server last said, as a decision: what "unchanged" is. */
  private readonly baseline = signal<PlanDraft | null>(null);

  /** What the person has decided now. */
  protected readonly draft = computed<PlanDraft>(() => {
    const value = this.values();
    const plan = this.plan();
    return {
      subject: value.subject,
      body: value.body,
      replyBy: value.replyBy,
      suppliers: value.suppliers.map((supplier, index) => ({
        supplierId: plan?.suppliers[index]?.supplierId ?? 0,
        included: supplier.lines,
        own: supplier.own,
        subject: supplier.subject,
        body: supplier.body,
      })),
    };
  });
  protected readonly dirty = computed(() => {
    const baseline = this.baseline();
    return baseline !== null && !sameDraft(this.draft(), baseline);
  });

  protected readonly canEdit = computed(() => this.plan()?.canSend === true);
  protected readonly busy = computed(() => this.working() !== null);
  /** The mailbox can send; where nobody could say, it is taken as it can, and the server says when it cannot. */
  protected readonly mailReady = computed(() => this.sender()?.canSend ?? true);
  /** How many lines each supplier is asked about, as decided now. */
  protected readonly asked = computed(() => (this.plan()?.suppliers ?? []).map((supplier, index) => askedLineIds(supplier, this.draft().suppliers[index]).length));
  protected readonly suppliersAskedCount = computed(() => {
    const plan = this.plan();
    return plan === null ? 0 : suppliersAsked(plan, this.draft());
  });
  /** The suppliers that can go now. */
  protected readonly ready = computed(() => (this.plan()?.suppliers ?? []).filter((supplier, index) => canSendNow(supplier, this.asked()[index])));
  protected readonly canSave = computed(() => this.canEdit() && this.dirty() && !this.busy());
  protected readonly canSendAll = computed(() => this.canEdit() && !this.busy() && this.mailReady() && this.ready().length > 0);
  protected readonly wordsAreDefault = computed(() => {
    const plan = this.plan();
    const value = this.values();
    return plan !== null && value.subject === plan.defaultSubject && value.body === plan.defaultBody;
  });
  protected readonly state = computed(() => {
    const plan = this.plan();
    if (plan === null) {
      return '';
    }
    if (this.dirty()) {
      return 'You have changes that are not saved yet. They are saved when you send, too.';
    }
    const [sent, returned] = (['sent', 'undelivered'] as const).map((status) => plan.suppliers.filter((supplier) => supplier.status === status).length);
    const back = returned === 0 ? '' : ` ${returned} could not be delivered.`;
    return sent > 0 ? `${sent} of ${plan.suppliers.length} sent.${back}` : returned > 0 ? back.trim() : 'Nothing is sent yet.';
  });
  protected readonly doing = computed(() => {
    const working = this.working();
    switch (working?.kind) {
      case 'save':
        return 'Saving the suppliers…';
      case 'preview':
        return `Making the sheet for ${this.nameOf(working.code)}…`;
      case 'send':
        return `Sending the enquiry to ${this.nameOf(working.code)}…`;
      case 'all':
        return 'Sending the enquiries…';
      case 'compare':
        return 'Opening the price comparison…';
      default:
        return '';
    }
  });
  protected readonly bulkTones = BULK_TONES;
  protected readonly bulkLabel = (state: BulkRow['state']): string => BULK_LABELS[state];
  protected readonly uncoveredWords = uncoveredWords;
  protected readonly planFailure = computed(() => this.failures()[PLAN] ?? null);
  protected readonly bulkDone = computed(() => this.working()?.kind !== 'all' && this.bulk().length > 0);
  protected readonly uncoveredKey = (row: { readonly rfqLineId: number }): number => row.rfqLineId;

  private started = false;

  constructor() {
    // The plan is asked for the first time the tab is shown.
    effect(() => {
      if (this.active() && !this.started) {
        this.started = true;
        untracked(() => void this.load());
      }
    });

    effect(() => {
      const dirty = this.dirty();
      untracked(() => this.dirtyChange.emit(dirty));
    });
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    void this.loadSender();
    try {
      this.adopt(await firstValueFrom(this.api.enquiryPlan(this.rfq().id)));
      this.status.set('ready');
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  protected async loadSender(): Promise<void> {
    try {
      this.sender.set(await firstValueFrom(this.api.enquirySender()));
      this.senderProblem.set(null);
    } catch (error) {
      this.senderProblem.set(ApiError.from(error).message);
    }
  }

  protected groupAt(index: number): SupplierGroup {
    return this.form.controls.suppliers.at(index);
  }

  /** How the supplier with this ID is called to a person: its ID and name. */
  private nameOf(code: string): string {
    const supplier = this.plan()?.suppliers.find((candidate) => candidate.supplierCode === code);
    return supplier === undefined ? code : planSupplierLabel(supplier);
  }

  protected failureOf(code: string): CardFailure | null {
    return this.failures()[code] ?? null;
  }

  protected workingOn(code: string): 'preview' | 'send' | null {
    const working = this.working();
    return working !== null && 'code' in working && working.code === code ? working.kind : null;
  }

  /** Enter in a line of text would save the window that holds this tab, which is not what it is for here. */
  protected keepEnter(event: Event): void {
    if (event.target instanceof HTMLInputElement) {
      event.preventDefault();
    }
  }

  protected useStandardWords(): void {
    const plan = this.plan();
    if (plan !== null && this.canEdit()) {
      this.form.controls.subject.setValue(plan.defaultSubject);
      this.form.controls.body.setValue(plan.defaultBody);
      this.form.markAsDirty();
    }
  }

  protected discard(): void {
    const plan = this.plan();
    if (plan !== null) {
      this.adopt(plan);
    }
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) {
      return;
    }

    this.working.set({ kind: 'save' });
    try {
      if (await this.persist()) {
        this.notifications.success('The suppliers are saved.');
      }
    } finally {
      this.working.set(null);
    }
  }

  protected async preview(code: string, format: 'xlsx' | 'pdf'): Promise<void> {
    if (this.busy()) {
      return;
    }

    this.working.set({ kind: 'preview', code });
    this.clearFailure(code);
    try {
      const supplier = await this.saved(code);
      if (supplier === null) {
        return;
      }
      if (supplier.enquiryId === null) {
        this.fail(code, new ApiError(422, 'rfq_enquiry.not_planned', 'Choose at least one line to ask this supplier about, and the sheet can be made.'));
        return;
      }

      const rfq = this.rfq();
      const name = await this.downloads.download(this.api.enquirySheetUrl(rfq.id, supplier.enquiryId), `${rfq.number} enquiry ${code}.${format}`, { format });
      this.notifications.success(`The sheet was saved as ${name}.`);
    } catch (error) {
      await this.refuse(code, error);
    } finally {
      this.working.set(null);
    }
  }

  protected async send(code: string): Promise<void> {
    if (this.busy() || !this.canEdit()) {
      return;
    }

    const rfq = this.rfq();
    const yes = await this.confirm.ask({
      title: 'Send this enquiry?',
      message: `${sentence(`The enquiry for ${rfq.number} will be emailed to supplier ${this.nameOf(code)}${this.fromWords()}`)} It goes at once and cannot be called back.`,
      confirmLabel: 'Send',
      cancelLabel: 'Not yet',
    });
    if (!yes) {
      return;
    }

    this.working.set({ kind: 'send', code });
    this.clearFailure(code);
    try {
      const supplier = await this.saved(code);
      if (supplier === null) {
        return;
      }
      if (supplier.enquiryId === null) {
        this.fail(code, new ApiError(422, 'rfq_enquiry.not_planned', 'Choose at least one line to ask this supplier about, and it can be sent.'));
        return;
      }

      if (await this.sendOne(supplier)) {
        this.notifications.success(sentence(`The enquiry was sent to supplier ${this.nameOf(code)}`));
      }
    } catch (error) {
      await this.refuse(code, error);
    } finally {
      this.working.set(null);
    }
  }

  protected async sendAll(): Promise<void> {
    if (!this.canSendAll()) {
      return;
    }

    const rfq = this.rfq();
    const names = this.ready().map(planSupplierLabel);
    const yes = await this.confirm.ask({
      title: 'Send to all that are ready?',
      message: `${sentence(`The enquiry for ${rfq.number} will be emailed, one after another, to ${joinNames(names)}${this.fromWords()}`)} They go at once and cannot be called back.`,
      confirmLabel: 'Send them',
      cancelLabel: 'Not yet',
    });
    if (!yes) {
      return;
    }

    this.working.set({ kind: 'all' });
    this.bulk.set([]);
    this.failures.set({});
    try {
      if (!(await this.persistFirst())) {
        return;
      }

      const rows = (this.plan()?.suppliers ?? []).filter((supplier, index) => canSendNow(supplier, askedLineIds(supplier, this.draft().suppliers[index]).length)).map((supplier) => supplier.supplierCode);
      this.bulk.set(rows.map((code) => ({ code, name: this.nameOf(code), state: 'waiting', text: 'Waiting' })));
      await this.runAll(rows);
    } finally {
      this.working.set(null);
    }
  }

  protected clearBulk(): void {
    this.bulk.set([]);
  }

  /**
   * Goes to the comparison of the prices the suppliers gave for this RFQ, which is a page of its own: the window goes with the page it is over. What is decided here is saved first, and what
   * else is unsaved in the window is asked about.
   */
  protected async compare(): Promise<void> {
    if (this.busy()) {
      return;
    }

    this.working.set({ kind: 'compare' });
    this.clearFailure(PLAN);
    try {
      if (this.dirty() && this.canEdit() && !(await this.persist())) {
        return;
      }
      if (!(await this.mayLeave())) {
        return;
      }

      const why = await this.comparisons.open(this.rfq());
      if (why !== null) {
        this.failures.update((held) => ({ ...held, [PLAN]: { text: why } }));
      }
    } finally {
      this.working.set(null);
    }
  }

  /** Nothing in the window is unsaved, or the person lets it go. */
  private async mayLeave(): Promise<boolean> {
    // The window hears that this tab has nothing unsaved any more with the next rendering, and not before.
    await new Promise<void>((resolve) => afterNextRender(() => resolve(), { injector: this.injector }));
    return (
      !(this.window?.dirty() ?? false) ||
      this.confirm.ask({
        title: this.uiText.discardTitle,
        message: 'You have changes to this RFQ that are not saved. If you go to the prices now, they are lost.',
        confirmLabel: this.uiText.discard,
        cancelLabel: this.uiText.keepEditing,
        tone: 'danger',
      })
    );
  }

  // --- what saving and sending are made of -----------------------------------------------------------------------------------------------

  /** The words of where it goes out from, when the address is known. */
  private fromWords(): string {
    const address = this.sender()?.address;
    return address ? `, from ${address}` : '';
  }

  /** What is on a supplier's card, once everything the person has decided is saved: saved first when there is something to save. */
  private async saved(code: string): Promise<EnquirySupplierPlan | null> {
    const supplier = this.plan()?.suppliers.find((candidate) => candidate.supplierCode === code);
    if (supplier === undefined) {
      return null;
    }

    if ((this.dirty() || supplier.enquiryId === null) && this.canEdit() && !(await this.persist())) {
      return null;
    }

    return this.plan()?.suppliers.find((candidate) => candidate.supplierCode === code) ?? null;
  }

  /** Saves what is decided when there is something to save: the person's changes, or suppliers that are offered and were never saved. */
  private async persistFirst(): Promise<boolean> {
    const plan = this.plan();
    const unsaved = plan?.suppliers.some((supplier) => supplier.enquiryId === null && !isLocked(supplier)) ?? false;
    return !(this.dirty() || unsaved) || (await this.persist());
  }

  /** Sends the decision, and shows what the server holds from then on. Says whether it was taken. */
  private async persist(): Promise<boolean> {
    const plan = this.plan();
    if (plan === null) {
      return false;
    }

    this.form.markAllAsTouched();
    if (this.form.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return false;
    }

    applyServerErrors(this.form, {});
    try {
      this.adopt(await firstValueFrom(this.api.saveEnquiryPlan(this.rfq().id, planInputOf(plan, this.draft()))), true);
      return true;
    } catch (error) {
      const refused = ApiError.from(error);
      const unplaced = applyServerErrors(this.form, refused.fieldErrors);
      if (Object.keys(refused.fieldErrors).length === 0) {
        await this.refuse(PLAN, error);
        return false;
      }

      // What has a field to stand beside is said there, and the first is where the person is taken; what has none is said above.
      focusFirstInvalid(this.host.nativeElement);
      if (unplaced.length > 0) {
        this.failures.update((held) => ({ ...held, [PLAN]: { text: unplaced.join(' ') } }));
      }
      return false;
    }
  }

  /** Sends one enquiry, asking the person to confirm first when the customer is named. Says whether it went. */
  private async sendOne(supplier: EnquirySupplierPlan): Promise<boolean> {
    const rfq = this.rfq();
    let acknowledge = false;
    let held = supplier;
    for (;;) {
      if (held.warnings.length > 0 && !acknowledge) {
        if (!(await this.confirmNamed(held))) {
          return false;
        }
        acknowledge = true;
      }

      try {
        this.adopt(await firstValueFrom(this.api.sendEnquiry(rfq.id, held.enquiryId as number, acknowledge)), true);
        return true;
      } catch (error) {
        if (ApiError.from(error).code === NEEDS_ACKNOWLEDGEMENT && !acknowledge) {
          // The server sees what the person has not seen (the words were saved just now): the plan says where, and they are asked.
          const fresh = await firstValueFrom(this.api.enquiryPlan(rfq.id));
          this.adopt(fresh, true);
          held = fresh.suppliers.find((candidate) => candidate.supplierId === held.supplierId) ?? held;
          if (held.warnings.length === 0) {
            throw error;
          }
          continue;
        }
        throw error;
      }
    }
  }

  private confirmNamed(supplier: EnquirySupplierPlan): Promise<boolean> {
    const where = supplier.warnings.map((warning) => warning.message).join(' ');
    return this.confirm.ask({
      title: 'The customer is named',
      message: `${where} Send the enquiry to supplier ${planSupplierLabel(supplier)} all the same?`,
      confirmLabel: 'Send anyway',
      cancelLabel: 'Not yet',
      tone: 'danger',
    });
  }

  private async runAll(codes: readonly string[]): Promise<void> {
    const rfq = this.rfq();
    let sent = 0;
    let stopped = false;
    for (const code of codes) {
      if (stopped) {
        this.mark(code, 'skipped', NOT_TRIED_WORDS);
        continue;
      }

      const supplier = this.plan()?.suppliers.find((candidate) => candidate.supplierCode === code);
      if (supplier === undefined || supplier.enquiryId === null) {
        this.mark(code, 'skipped', 'Not tried: it is not saved.');
        continue;
      }
      if (supplier.warnings.length > 0) {
        this.mark(code, 'skipped', 'Names the customer. Send it on its own to confirm.');
        continue;
      }

      this.mark(code, 'sending', 'Sending…');
      try {
        this.adopt(await firstValueFrom(this.api.sendEnquiry(rfq.id, supplier.enquiryId, false)), true);
        this.mark(code, 'sent', 'Sent');
        sent++;
      } catch (error) {
        const failure = enquiryFailure(error);
        this.mark(code, mayHaveGone(ApiError.from(error)) ? 'unknown' : 'failed', failure.text);
        if (failure.stops) {
          stopped = true;
          await this.loadSender();
        } else if (failure.reload) {
          await this.reload();
        }
      }
    }

    const summary = `${sent} of ${codes.length} ${codes.length === 1 ? 'enquiry' : 'enquiries'} sent.`;
    if (sent === codes.length) {
      this.notifications.success(summary);
    } else {
      this.notifications.warning(summary);
    }
  }

  private mark(code: string, state: BulkRow['state'], text: string): void {
    this.bulk.update((rows) => rows.map((row) => (row.code === code ? { ...row, state, text } : row)));
  }

  // --- what the server says -----------------------------------------------------------------------------------------------------------

  /** Shows what the server holds as the decision, and the form as it: nothing in it is changed any more. */
  private adopt(plan: RfqEnquiryPlan, announce = false): void {
    const draft = draftOf(plan);
    const { subject, body, replyBy, suppliers } = this.form.controls;
    subject.reset(draft.subject);
    body.reset(draft.body);
    replyBy.reset(draft.replyBy);
    suppliers.clear();
    plan.suppliers.forEach((supplier, index) => suppliers.push(this.groupOf(draft.suppliers[index])));
    this.baseline.set(draft);
    this.plan.set(plan);
    this.failures.set({});
    if (announce) {
      this.planChanged.emit(plan);
    }
  }

  private groupOf(decided: SupplierDraft): SupplierGroup {
    const own = new FormControl(decided.own, { nonNullable: true });
    const subject = new FormControl(decided.subject, { nonNullable: true, validators: [Validators.maxLength(OWN_SUBJECT_MAX), ownWords(own, () => this.rfq().number)] });
    const body = new FormControl(decided.body, { nonNullable: true, validators: [Validators.maxLength(OWN_BODY_MAX), ownWords(own, null)] });
    // Words that are switched on or off are judged again.
    own.valueChanges.subscribe(() => {
      subject.updateValueAndValidity();
      body.updateValueAndValidity();
    });
    return new FormGroup({ own, subject, body, lines: new FormArray(decided.included.map((flag) => new FormControl(flag, { nonNullable: true }))) });
  }

  /** Asks for what the server holds again: the tab was out of date. */
  private async reload(): Promise<void> {
    try {
      this.adopt(await firstValueFrom(this.api.enquiryPlan(this.rfq().id)), true);
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  private clearFailure(key: string): void {
    this.failures.update((held) => {
      const rest: Record<string, CardFailure> = { ...held };
      delete rest[key];
      return rest;
    });
  }

  private fail(key: string, error: unknown): void {
    const { text } = enquiryFailure(error);
    this.failures.update((held) => ({ ...held, [key]: { text } }));
  }

  /** Says what was refused, where it belongs, and reads the tab again when it was out of date, or the mailbox when that cannot send. */
  private async refuse(key: string, error: unknown): Promise<void> {
    const failure = enquiryFailure(error);
    if (failure.stops) {
      await this.loadSender();
    }
    if (failure.reload) {
      await this.reload();
    }
    // After the reading, which clears what was said before.
    this.failures.update((held) => ({ ...held, [key]: { text: failure.text } }));
  }
}
