import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild, type WritableSignal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, type ValidationErrors } from '@angular/forms';
import { ApiError, WorkingContextStore } from '@erp/core';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  Disclosure,
  EmptyState,
  FormActions,
  FormGrid,
  FormSpan,
  MultiSelect,
  NotificationService,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  SaveButton,
  Select,
  Skeleton,
  TextInput,
  Textarea,
  applyServerErrors,
  focusFirstInvalid,
  provideValidationMessages,
  type SelectOption,
} from '@erp/ui';
import { Subject, concatMap, firstValueFrom, forkJoin, map, startWith } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ProposalSettingsCard } from './proposal-settings';
import { ReplyMailboxState } from './reply-mailbox';
import { RfqSettingsApi, type ProposalSettings, type ProposalSettingsInput, type RfqSettings, type RoleChoice, type SaveRfqSettingsInput } from './rfq-settings-api';

type Status = 'loading' | 'ready' | 'error';

/** What the choice holds while no role is chosen: no role has this number, and a select needs something to stand on. */
const NO_ROLE = 0;

/** The server's limits on the words of the enquiry. */
export const SUBJECT_MAX = 300;
export const BODY_MAX = 10_000;
/** The most roles that can be told of a quotation. */
export const ROLES_MAX = 50;

/** Where the RFQ's number goes, and where the day to reply by goes: the words are filled in when an enquiry is made. */
const NUMBER = '{number}';
const REPLY_BY = '{replyBy}';

/** The subject of an enquiry holds the RFQ's number (a supplier's reply is found by it), whatever case it is written in. */
const holdsNumber = (subject: string): boolean => subject.toLowerCase().includes(NUMBER.toLowerCase());

/** The role that is saved for something, with the name it had when it was chosen; null while there is none. */
const chosenRole = (id: number | null | undefined, name: string | null | undefined): RoleChoice | null => (id == null ? null : { id, name: name ?? '' });

/** What was typed, or nothing when it is only blanks: the server treats a blank as "use the standard text". */
const blankToNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/** The same roles, in whatever order they were ticked. */
const sameRoles = (first: readonly number[], second: readonly number[]): boolean => first.length === second.length && first.every((id) => second.includes(id));

const subjectNeedsNumber = (control: AbstractControl): ValidationErrors | null => {
  const subject = String(control.value ?? '').trim();
  return subject === '' || holdsNumber(subject) ? null : { subjectNumber: true };
};

/**
 * Operations, RFQ settings: what the company has chosen about its RFQs, in five cards.
 *
 *  - **Who approves RFQs**: the role whose members decide. Everybody in the role is told when an RFQ is submitted, and any one of them can approve or return
 *    it; an RFQ keeps the role it was submitted to, so a change affects the RFQs submitted after it. The choice is saved as it is made, like the
 *    branch-wise settings, so there is nothing left unsaved to lose.
 *  - **Who approves cost sheets**: the same for the cost sheets that are made from the prices (docs/adr/0070). To open one its members also need the right to see
 *    cost sheets, which show what an item costs and the profit on it: a role does not give that by being chosen here.
 *  - **Supplier quotations**: the roles whose members are told when a supplier's quotation arrives, beside whoever made the RFQ (docs/adr/0066, 0074). They are ticked one after another, so they are saved
 *    with a button of their own. A role that was chosen and is switched off now is still shown, and stays until it is taken away. Below them stands how the reading of
 *    the mailbox goes that the quotations come from (`erp-reply-mailbox`).
 *  - **Email to suppliers**: the subject and message the enquiry to each supplier starts from. They are words, so they are saved with Save and not as they are
 *    typed. The subject must hold `{number}`; the message may hold `{number}` and `{replyBy}`. Left empty, the standard text is used (it is shown, as the
 *    placeholder and under "The standard text"), and "Use the standard text" empties both. What an RFQ says can still be changed on the RFQ itself.
 *
 *  - **Proposals**: what a proposal to a customer starts with (`erp-proposal-settings`).
 *
 * The server saves everything at once, so every save sends the whole of what is saved with the part that changed: saving the role sends the words as they
 * are saved (never what is typed and not saved yet), and saving the words sends the role as it is saved. The role that approves cost sheets and the roles that are
 * told are sent only when it is them that are saved: left out, they stay. Saves wait for each other, each with the version the one before it was given. After each, a box the person has not
 * touched shows what is saved, and one they have changed keeps what they put in it. Leaving with something that was not saved asks first.
 */
@Component({
  selector: 'erp-rfq-settings-page',
  imports: [
    ReactiveFormsModule,
    Alert,
    Button,
    CancelButton,
    Card,
    Disclosure,
    EmptyState,
    FormActions,
    FormGrid,
    FormSpan,
    MultiSelect,
    Page,
    PageHeader,
    ProposalSettingsCard,
    ReplyMailboxState,
    SaveButton,
    Select,
    Skeleton,
    TextInput,
    Textarea,
  ],
  providers: [provideValidationMessages({ subjectNumber: () => `The subject must contain ${NUMBER}, where the RFQ number goes.` })],
  templateUrl: './rfq-settings-page.html',
  styleUrl: './rfq-settings-page.scss',
})
export class RfqSettingsPage {
  private readonly api = inject(RfqSettingsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly context = inject(WorkingContextStore);

  protected readonly subjectMax = SUBJECT_MAX;
  protected readonly bodyMax = BODY_MAX;
  protected readonly rolesMax = ROLES_MAX;
  protected readonly number = NUMBER;
  protected readonly replyBy = REPLY_BY;

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.rfqSettings.edit));
  protected readonly status = signal<Status>('loading');
  protected readonly failure = signal('');

  /** What the company has saved, and the roles that can be chosen. */
  protected readonly saved = signal<RfqSettings | null>(null);
  private readonly roles = signal<readonly RoleChoice[]>([]);
  /** The role in the box: its id, or `NO_ROLE`. */
  protected readonly choice = new FormControl(NO_ROLE, { nonNullable: true });
  /** The same for the role that approves cost sheets. */
  protected readonly costChoice = new FormControl(NO_ROLE, { nonNullable: true });

  /** The words of the enquiry, as they are typed. Empty is the standard text. */
  protected readonly text = new FormGroup({
    enquirySubject: new FormControl('', { nonNullable: true, validators: [subjectNeedsNumber] }),
    enquiryBody: new FormControl('', { nonNullable: true }),
  });
  private readonly typed = toSignal(
    this.text.valueChanges.pipe(
      map(() => this.text.getRawValue()),
      startWith(this.text.getRawValue()),
    ),
    { requireSync: true },
  );
  /** What the words were when they were last filled from the server. */
  private readonly baseline = signal({ enquirySubject: '', enquiryBody: '' });
  protected readonly savingText = signal(false);
  /** What the server said about the words that no field could take. */
  protected readonly textFailure = signal<string | null>(null);

  protected readonly dirty = computed(() => this.typed().enquirySubject !== this.baseline().enquirySubject || this.typed().enquiryBody !== this.baseline().enquiryBody);
  protected readonly canSaveText = computed(() => this.canEdit() && this.dirty() && !this.savingText());
  /** Nothing is written in either box: the standard text is what an enquiry starts from. */
  protected readonly standardTyped = computed(() => this.typed().enquirySubject.trim() === '' && this.typed().enquiryBody.trim() === '');
  protected readonly textStatus = computed(() => {
    if (this.dirty()) {
      return 'You have changes that are not saved yet.';
    }
    const settings = this.saved();
    return settings?.enquirySubject != null || settings?.enquiryBody != null ? 'This company uses its own words.' : 'This company uses the standard text.';
  });

  private readonly approver = computed(() => chosenRole(this.saved()?.approverRoleId, this.saved()?.approverRoleName));
  private readonly costApprover = computed(() => chosenRole(this.saved()?.costSheetApproverRoleId, this.saved()?.costSheetApproverRoleName));
  /** The server knows cost sheets, so somebody can be chosen to approve them. */
  protected readonly hasCostSheets = computed(() => this.saved()?.costSheetApproverRoleId !== undefined);

  /** The name of a role that was chosen and can no longer be, because it is switched off or gone: the one it had. Null while it can. */
  protected readonly lostRole = computed(() => this.lostName(this.approver()));
  protected readonly lostCostRole = computed(() => this.lostName(this.costApprover()));

  protected readonly options = computed(() => this.optionsWith(this.approver()));
  protected readonly costOptions = computed(() => this.optionsWith(this.costApprover()));

  /** The roles that are told of a quotation, as they are ticked. */
  protected readonly told = new FormGroup({ quotationRoleIds: new FormControl<readonly number[]>([], { nonNullable: true }) });
  private readonly ticked = toSignal(
    this.told.valueChanges.pipe(
      map(() => this.told.getRawValue().quotationRoleIds),
      startWith(this.told.getRawValue().quotationRoleIds),
    ),
    { requireSync: true },
  );
  /** Which roles were ticked when they were last filled from the server. */
  private readonly toldBefore = signal<readonly number[]>([]);
  protected readonly savingTold = signal(false);
  /** What the server said about the roles that the box could not take. */
  protected readonly toldFailure = signal<string | null>(null);

  protected readonly toldChanged = computed(() => !sameRoles(this.ticked(), this.toldBefore()));
  protected readonly canSaveTold = computed(() => this.canEdit() && this.toldChanged() && !this.savingTold());
  protected readonly toldStatus = computed(() => {
    if (this.toldChanged()) {
      return 'You have changes that are not saved yet.';
    }
    return this.toldBefore().length === 0 ? 'No role is chosen: only whoever created the RFQ is told.' : '';
  });

  /** The roles that are told and cannot be chosen any more: they are switched off or gone. */
  private readonly lost = computed(() => (this.saved()?.quotationRoles ?? []).filter((chosen) => !this.roles().some((role) => role.id === chosen.id)));
  /** Their names, or null when every role that is told can be. */
  protected readonly lostTold = computed(() => (this.lost().length === 0 ? null : this.lost().map((role) => role.name).join(', ')));
  /** What can be ticked: the roles that are switched on, and after them the chosen ones that are not, so that the box says what is saved and they can be taken away. */
  protected readonly toldOptions = computed<readonly SelectOption<number>[]>(() => [
    ...this.roles().map((role) => ({ value: role.id, label: role.name })),
    ...this.lost().map((role) => ({ value: role.id, label: role.name, description: 'Switched off or gone' })),
  ]);

  private readonly offering = viewChild(ProposalSettingsCard);

  /** Saves, one at a time: each starts from what the one before it saved, so its version is the current one. */
  private readonly queue = new Subject<() => Promise<void>>();

  constructor() {
    // The settings belong to a company: another company is other settings.
    effect(() => {
      const company = this.context.selection().companyId;
      untracked(() => {
        if (company !== null) {
          void this.load();
        }
      });
    });

    this.queue.pipe(concatMap((job) => job()), takeUntilDestroyed()).subscribe();
    this.choice.valueChanges.pipe(takeUntilDestroyed()).subscribe((role) => this.queue.next(() => this.saveRole({ approverRoleId: role === NO_ROLE ? null : role })));
    this.costChoice.valueChanges.pipe(takeUntilDestroyed()).subscribe((role) => this.queue.next(() => this.saveRole({ costSheetApproverRoleId: role })));
  }

  private lostName(role: RoleChoice | null): string | null {
    return role !== null && !this.roles().some((one) => one.id === role.id) ? role.name || 'it' : null;
  }

  /** The roles that can be chosen, and the one that is, even when it can no longer be chosen again: the box says what is saved. */
  private optionsWith(role: RoleChoice | null): readonly SelectOption<number>[] {
    const options: SelectOption<number>[] = [{ value: NO_ROLE, label: 'No role chosen' }, ...this.roles().map((one) => ({ value: one.id, label: one.name }))];
    return role === null || this.lostName(role) === null ? options : [...options, { value: role.id, label: role.name || 'A role that is gone', description: 'Switched off or gone' }];
  }

  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && (this.dirty() || this.toldChanged() || this.offering()?.dirty() === true);
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    try {
      const { settings, roles } = await firstValueFrom(forkJoin({ settings: this.api.get(), roles: this.api.roles() }));
      this.roles.set(roles);
      this.adopt(settings);
      // These are the settings of the company that is worked in now: nothing that was typed for another one stays.
      this.adoptText(settings);
      this.adoptTold(settings);
      this.status.set('ready');
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  /** Puts both boxes empty: the enquiry then starts from the standard text. Saving is the person's to do. */
  protected useStandardText(): void {
    this.text.setValue({ enquirySubject: '', enquiryBody: '' });
    this.text.markAsDirty();
    this.textFailure.set(null);
  }

  /** Goes back to the words that are saved. */
  protected discardText(): void {
    const settings = this.saved();
    if (settings !== null) {
      this.adoptText(settings);
    }
  }

  protected saveText(): void {
    if (!this.canSaveText()) {
      return;
    }

    // What is wrong with the words is said beside them, where the person is taken to: nothing is sent.
    this.text.markAllAsTouched();
    if (this.text.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    this.savingText.set(true);
    this.textFailure.set(null);
    applyServerErrors(this.text, {});
    this.queue.next(() => this.persistText());
  }

  protected saveTold(): void {
    if (!this.canSaveTold()) {
      return;
    }

    this.savingTold.set(true);
    this.toldFailure.set(null);
    applyServerErrors(this.told, {});
    this.queue.next(() => this.persistTold());
  }

  /** Saves the choice of one of the two roles that approve. */
  private async saveRole(chosen: Pick<SaveRfqSettingsInput, 'approverRoleId'> | Pick<SaveRfqSettingsInput, 'costSheetApproverRoleId'>): Promise<void> {
    const current = this.saved();
    if (current === null) {
      return;
    }

    try {
      const saved = await firstValueFrom(
        // The words as they are saved: what is typed and not saved yet is not saved by the choice of a role.
        this.api.save({ approverRoleId: current.approverRoleId, enquirySubject: current.enquirySubject, enquiryBody: current.enquiryBody, version: current.version, ...chosen }),
      );
      this.saved.set(saved);
      this.notifications.success('Setting saved.');
    } catch (error) {
      // What is on screen is not what is saved: say why, and show what is. What was typed in the words is kept.
      this.notifications.error(ApiError.from(error).message);
      await this.reload();
    }
  }

  private async persistText(): Promise<void> {
    const current = this.saved();
    if (current === null) {
      this.savingText.set(false);
      return;
    }

    const { enquirySubject, enquiryBody } = this.text.getRawValue();
    try {
      const saved = await firstValueFrom(
        this.api.save({ approverRoleId: current.approverRoleId, enquirySubject: blankToNull(enquirySubject), enquiryBody: blankToNull(enquiryBody), version: current.version }),
      );
      this.adopt(saved);
      this.adoptText(saved);
      this.notifications.success('The text of the email to suppliers is saved.');
    } catch (error) {
      await this.refused(error, this.text, this.textFailure);
    } finally {
      this.savingText.set(false);
    }
  }

  private async persistTold(): Promise<void> {
    const current = this.saved();
    if (current === null) {
      this.savingTold.set(false);
      return;
    }

    try {
      const saved = await firstValueFrom(
        this.api.save({
          approverRoleId: current.approverRoleId,
          enquirySubject: current.enquirySubject,
          enquiryBody: current.enquiryBody,
          quotationRoleIds: this.told.getRawValue().quotationRoleIds,
          version: current.version,
        }),
      );
      this.adopt(saved);
      this.adoptTold(saved);
      this.notifications.success('The roles that are told of supplier quotations are saved.');
    } catch (error) {
      await this.refused(error, this.told, this.toldFailure);
    } finally {
      this.savingTold.set(false);
    }
  }

  /** Saves what a proposal starts with, after whatever is being saved already. Null when somebody else saved the settings meanwhile: that is said, and what is saved now is read. */
  protected readonly persistProposals = (proposals: ProposalSettingsInput): Promise<ProposalSettings | null> =>
    new Promise((resolve, reject) =>
      this.queue.next(async () => {
        const current = this.saved();
        if (current === null) {
          resolve(null);
          return;
        }

        const { approverRoleId, enquirySubject, enquiryBody, version } = current;
        try {
          const saved = await firstValueFrom(this.api.save({ approverRoleId, enquirySubject, enquiryBody, proposals, version }));
          this.adopt(saved);
          resolve(saved.proposals ?? null);
        } catch (error) {
          const refused = ApiError.from(error);
          if (refused.status !== 409) {
            reject(refused);
            return;
          }
          this.notifications.error(refused.message);
          await this.reload();
          resolve(null);
        }
      }),
    );

  /** A save of a form that was refused: what the server said stands beside its field, and what no field could take in `failure`. */
  private async refused(error: unknown, form: FormGroup, failure: WritableSignal<string | null>): Promise<void> {
    const refused = ApiError.from(error);
    if (refused.status === 409) {
      // Somebody saved the settings meanwhile: what is saved now is shown, and what was changed here stays as it is, to be saved again.
      this.notifications.error(refused.message);
      await this.reload();
      return;
    }

    const unplaced = applyServerErrors(form, refused.fieldErrors);
    failure.set(Object.keys(refused.fieldErrors).length === 0 ? refused.message : unplaced.length > 0 ? unplaced.join(' ') : 'Nothing was saved. Look at what is marked below.');
  }

  /** Asks for what is saved, and shows it. */
  private async reload(): Promise<void> {
    try {
      const { settings, roles } = await firstValueFrom(forkJoin({ settings: this.api.get(), roles: this.api.roles() }));
      this.roles.set(roles);
      this.adopt(settings);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  /** Shows what is saved. A box that the person has changed keeps what is in it; one that they have not follows. */
  private adopt(settings: RfqSettings): void {
    const [textIsTheirs, toldIsTheirs] = [this.dirty(), this.toldChanged()];
    this.saved.set(settings);
    this.choice.setValue(settings.approverRoleId ?? NO_ROLE, { emitEvent: false });
    this.costChoice.setValue(settings.costSheetApproverRoleId ?? NO_ROLE, { emitEvent: false });
    if (!textIsTheirs) {
      this.adoptText(settings);
    }
    if (!toldIsTheirs) {
      this.adoptTold(settings);
    }
  }

  private adoptText(settings: RfqSettings): void {
    const value = { enquirySubject: settings.enquirySubject ?? '', enquiryBody: settings.enquiryBody ?? '' };
    this.text.reset(value);
    this.baseline.set(value);
    this.textFailure.set(null);
  }

  private adoptTold(settings: RfqSettings): void {
    const quotationRoleIds = settings.quotationRoles.map((role) => role.id);
    this.told.reset({ quotationRoleIds });
    this.toldBefore.set(quotationRoleIds);
    this.toldFailure.set(null);
  }
}
