import { Component, ElementRef, computed, effect, inject, signal, untracked } from '@angular/core';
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
import { RfqSettingsApi, type RfqSettings, type RoleChoice } from './rfq-settings-api';

type Status = 'loading' | 'ready' | 'error';

/** What the choice holds while no role is chosen: no role has this number, and a select needs something to stand on. */
const NO_ROLE = 0;

/** The server's limits on the words of the enquiry. */
export const SUBJECT_MAX = 300;
export const BODY_MAX = 10_000;

/** Where the RFQ's number goes, and where the day to reply by goes: the words are filled in when an enquiry is made. */
const NUMBER = '{number}';
const REPLY_BY = '{replyBy}';

/** The subject of an enquiry holds the RFQ's number (a supplier's reply is found by it), whatever case it is written in. */
const holdsNumber = (subject: string): boolean => subject.toLowerCase().includes(NUMBER.toLowerCase());

/** What was typed, or nothing when it is only blanks: the server treats a blank as "use the standard text". */
const blankToNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

const subjectNeedsNumber = (control: AbstractControl): ValidationErrors | null => {
  const subject = String(control.value ?? '').trim();
  return subject === '' || holdsNumber(subject) ? null : { subjectNumber: true };
};

/**
 * Operations, RFQ settings: what the company has chosen about its RFQs, in two cards.
 *
 *  - **Who approves RFQs**: the role whose members decide. Everybody in the role is told when an RFQ is submitted, and any one of them can approve or return
 *    it; an RFQ keeps the role it was submitted to, so a change affects the RFQs submitted after it. The choice is saved as it is made, like the
 *    branch-wise settings, so there is nothing left unsaved to lose.
 *  - **Email to suppliers**: the subject and message the enquiry to each supplier starts from. They are words, so they are saved with Save and not as they are
 *    typed. The subject must hold `{number}`; the message may hold `{number}` and `{replyBy}`. Left empty, the standard text is used (it is shown, as the
 *    placeholder and under "The standard text"), and "Use the standard text" empties both. What an RFQ says can still be changed on the RFQ itself.
 *
 * The server saves everything at once, so every save sends the whole of what is saved with the part that changed: saving the role sends the words as they
 * are saved (never what is typed and not saved yet), and saving the words sends the role as it is saved. Saves wait for each other, each with the version the
 * one before it was given. Leaving with words that were not saved asks first.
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
    Page,
    PageHeader,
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

  /** The role that was chosen is no longer one that can be: it is switched off or gone. Its name is the one it had. */
  protected readonly lostRole = computed(() => {
    const settings = this.saved();
    return settings?.approverRoleId != null && !this.roles().some((role) => role.id === settings.approverRoleId) ? (settings.approverRoleName ?? 'it') : null;
  });

  protected readonly options = computed<readonly SelectOption<number>[]>(() => {
    const options: SelectOption<number>[] = [{ value: NO_ROLE, label: 'No role chosen' }, ...this.roles().map((role) => ({ value: role.id, label: role.name }))];
    const settings = this.saved();
    // The role that is chosen is shown even when it can no longer be chosen again, so that the box says what is saved.
    if (settings?.approverRoleId != null && this.lostRole() !== null) {
      options.push({ value: settings.approverRoleId, label: settings.approverRoleName ?? 'A role that is gone', description: 'Switched off or gone' });
    }
    return options;
  });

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
    this.choice.valueChanges.pipe(takeUntilDestroyed()).subscribe((role) => this.queue.next(() => this.saveRole(role)));
  }

  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && this.dirty();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    try {
      const { settings, roles } = await firstValueFrom(forkJoin({ settings: this.api.get(), roles: this.api.roles() }));
      this.roles.set(roles);
      this.adopt(settings, true);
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

  private async saveRole(role: number): Promise<void> {
    const current = this.saved();
    if (current === null) {
      return;
    }

    try {
      const saved = await firstValueFrom(
        // The words as they are saved: what is typed and not saved yet is not saved by the choice of a role.
        this.api.save({ approverRoleId: role === NO_ROLE ? null : role, enquirySubject: current.enquirySubject, enquiryBody: current.enquiryBody, version: current.version }),
      );
      this.saved.set(saved);
      this.notifications.success('Setting saved.');
    } catch (error) {
      // What is on screen is not what is saved: say why, and show what is. What was typed in the words is kept.
      this.notifications.error(ApiError.from(error).message);
      await this.reload(false);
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
      this.adopt(saved, true);
      this.notifications.success('The text of the email to suppliers is saved.');
    } catch (error) {
      const refused = ApiError.from(error);
      if (refused.status === 409) {
        // Somebody saved the settings meanwhile: what is saved now is shown (the role), and the words stay as they are typed, to be saved again.
        this.notifications.error(refused.message);
        await this.reload(false);
        return;
      }

      const unplaced = applyServerErrors(this.text, refused.fieldErrors);
      this.textFailure.set(Object.keys(refused.fieldErrors).length === 0 ? refused.message : unplaced.length > 0 ? unplaced.join(' ') : 'Nothing was saved. Look at what is marked below.');
    } finally {
      this.savingText.set(false);
    }
  }

  /** Asks for what is saved, and shows it. The words in the boxes are replaced only when `withText` says so. */
  private async reload(withText: boolean): Promise<void> {
    try {
      const { settings, roles } = await firstValueFrom(forkJoin({ settings: this.api.get(), roles: this.api.roles() }));
      this.roles.set(roles);
      this.adopt(settings, withText);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  private adopt(settings: RfqSettings, withText: boolean): void {
    this.saved.set(settings);
    this.choice.setValue(settings.approverRoleId ?? NO_ROLE, { emitEvent: false });
    if (withText) {
      this.adoptText(settings);
    }
  }

  private adoptText(settings: RfqSettings): void {
    const value = { enquirySubject: settings.enquirySubject ?? '', enquiryBody: settings.enquiryBody ?? '' };
    this.text.reset(value);
    this.baseline.set(value);
    this.textFailure.set(null);
  }
}
