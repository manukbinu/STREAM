import { Component, ElementRef, afterNextRender, computed, effect, inject, Injector, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError, MailAccountApi, isStaleMail, mailFailureText, needsMailSetup, type MailAccount, type SaveMailAccountInput } from '@erp/core';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  FormActions,
  FormGrid,
  NotificationService,
  Page,
  PageHeader,
  PasswordInput,
  SaveButton,
  Skeleton,
  TextInput,
  applyServerErrors,
  focusFirstInvalid,
  localTime,
  toInstant,
  type AlertTone,
} from '@erp/ui';
import { firstValueFrom, map, startWith } from 'rxjs';
import type { HasUnsavedChanges } from '../unsaved-changes.guard';
import { CODE_DIGITS, isCode, secondsUntilNewCode } from './mail-code';

type Status = 'loading' | 'ready' | 'error';

/** The server's limits on what is typed (FluentValidation on the same fields). */
const ADDRESS_MAX = 254;
const NAME_MAX = 100;
const PASSWORD_MAX = 512;

/** The codes of a refusal that are about the code that was typed: they are said beside it. */
const CODE_FIELD_CODES: readonly string[] = ['mail.code_wrong', 'mail.code_expired', 'mail.code_missing', 'mail.code_tries'];

/** The codes that say the account is not in the state the screen thought it was in: it is read again. */
const OUT_OF_STEP_CODES: readonly string[] = ['mail.code_too_soon', 'mail.already_confirmed', 'mail.confirmation_not_needed', 'mail.sender_not_configured'];

interface FormValue {
  readonly address: string;
  readonly senderName: string;
  readonly username: string;
  readonly password: string;
}

const blankToNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/**
 * Settings, Mail: the person's own mail account, the address that mail goes out from when they send something themselves (an enquiry to a supplier), so
 * that replies come to them. It is about the person and not about a company, so it is open to everybody who is signed in and needs no permission.
 *
 *  - **What it asks for follows how the organization sends.** Through a mail server (`smtp`): the address, the name beside it, and the mailbox's user name
 *    (when it is not the address) and password. Through Microsoft 365: the address, and a proof that it is theirs, a code emailed to it (`needsConfirmation`).
 *    Where nothing is set up (`none`) the page says so and asks for the address all the same.
 *  - **The password is never shown.** The page says whether one is saved; typing nothing keeps it, and it is not kept in the page after saving.
 *  - **The status** at the top is the server's word on the saved account: mail can be sent as the person, or why not, in words to act on.
 *  - **A code** is asked for at most once a minute (the button says when it is allowed again); the confirmation is for the address that is saved, so a new
 *    address has to be saved first. A test email goes from the saved account to the person's own address, and waits to hear what the mail service says.
 *  - Leaving with changes that were not saved asks first.
 */
@Component({
  selector: 'erp-mail-account-page',
  imports: [ReactiveFormsModule, Alert, Button, CancelButton, Card, FormActions, FormGrid, Page, PageHeader, PasswordInput, SaveButton, Skeleton, TextInput],
  templateUrl: './mail-account-page.html',
  styleUrl: './mail-account-page.scss',
})
export class MailAccountPage implements HasUnsavedChanges {
  private readonly api = inject(MailAccountApi);
  private readonly notifications = inject(NotificationService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected readonly codeDigits = CODE_DIGITS;

  protected readonly status = signal<Status>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  /** What the server holds. */
  protected readonly account = signal<MailAccount | null>(null);
  protected readonly saving = signal(false);
  /** What the server said about saving that no field could take. */
  protected readonly failure = signal<string | null>(null);

  protected readonly form = new FormGroup({
    address: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email, Validators.maxLength(ADDRESS_MAX)] }),
    senderName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(NAME_MAX)] }),
    username: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(ADDRESS_MAX)] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(PASSWORD_MAX)] }),
  });
  protected readonly codeForm = new FormGroup({ code: new FormControl('', { nonNullable: true }) });

  private readonly values = toSignal(
    this.form.valueChanges.pipe(
      map(() => this.form.getRawValue()),
      startWith(this.form.getRawValue()),
    ),
    { requireSync: true },
  );
  /** What the form held when it was last filled from the server: a change is a difference from it. */
  private readonly baseline = signal<FormValue>(this.form.getRawValue());

  protected readonly dirty = computed(() => {
    const now = this.values();
    const then = this.baseline();
    return now.address !== then.address || now.senderName !== then.senderName || now.username !== then.username || now.password !== then.password;
  });
  /** Saving is allowed with changes, and the first time, when the form holds only the address the person signs in with. */
  protected readonly canSave = computed(() => !this.saving() && (this.dirty() || this.account()?.version === null));
  protected readonly saveStatus = computed(() =>
    this.dirty() ? 'You have changes that are not saved yet.' : this.account()?.version === null ? 'Nothing is saved yet.' : 'Everything you see here is saved.',
  );

  protected readonly showUsername = computed(() => this.account()?.mode === 'smtp');
  protected readonly showPassword = computed(() => this.account()?.needsPassword === true);
  protected readonly passwordHint = computed(() =>
    this.account()?.hasPassword ? 'A password is saved. Leave this empty to keep it.' : 'The password of your mailbox. Once it is saved it is never shown again.',
  );
  protected readonly nameHint = computed(() => {
    const suggested = this.account()?.suggestedName;
    return suggested ? `The name people see beside your address. Leave it empty to use ${suggested}.` : 'The name people see beside your address.';
  });
  protected readonly namePlaceholder = computed(() => this.account()?.suggestedName ?? undefined);

  /** The status of the saved account, in one alert: what the person can do now, or what stops them. */
  protected readonly state = computed<{ readonly tone: AlertTone; readonly text: string } | null>(() => {
    const account = this.account();
    if (account === null) {
      return null;
    }
    if (account.mode === 'none') {
      return { tone: 'info', text: 'Your administrator has not set up email sending yet. You can save your address now, and mail can be sent as you once they have.' };
    }
    if (account.canSend) {
      return { tone: 'success', text: 'Mail can be sent as you.' };
    }
    return { tone: 'warning', text: account.problem ?? 'Mail cannot be sent as you yet.' };
  });
  protected readonly pickup = computed(() => this.account()?.mode === 'pickup' && this.account()?.canSend === true);

  // --- confirming the address ---
  /** The address has to be proved, and the one that is saved has not been. */
  protected readonly confirming = computed(() => {
    const account = this.account();
    return account !== null && account.needsConfirmation && account.address !== null && !account.isConfirmed;
  });
  /** The person has typed another address than the one that is saved: the code is for the saved one. */
  protected readonly addressChanged = computed(() => this.values().address.trim() !== (this.account()?.address ?? ''));
  protected readonly codeBusy = signal(false);
  protected readonly confirmBusy = signal(false);
  protected readonly codeFailure = signal<string | null>(null);
  private readonly now = signal(Date.now());
  /** Seconds until another code may be asked for. */
  protected readonly wait = computed(() => secondsUntilNewCode(this.account()?.codeSentAt ?? null, this.now()));
  protected readonly codeNote = computed(() => {
    const account = this.account();
    const sent = toInstant(account?.codeSentAt ?? null);
    const expires = toInstant(account?.codeExpiresAt ?? null);
    if (account === null || sent === null) {
      return `A code of ${CODE_DIGITS} digits will be emailed to ${account?.address ?? 'you'}.`;
    }
    return expires === null
      ? `A code was sent to ${account.address} at ${localTime(sent)}.`
      : `A code was sent to ${account.address} at ${localTime(sent)}. It works until ${localTime(expires)}.`;
  });

  // --- the test email ---
  protected readonly testBusy = signal(false);
  protected readonly testResult = signal<{ readonly ok: boolean; readonly text: string } | null>(null);

  constructor() {
    // The clock only runs while a person is made to wait: once a second, to count down.
    const waiting = computed(() => this.wait() > 0);
    effect((onCleanup) => {
      if (waiting()) {
        const timer = setInterval(() => this.now.set(Date.now()), 1000);
        onCleanup(() => clearInterval(timer));
      }
    });

    void this.load();
  }

  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && this.dirty();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    this.loadFailure.set(null);
    try {
      this.adopt(await firstValueFrom(this.api.get()));
      this.status.set('ready');
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  /** Goes back to what is saved. */
  protected discard(): void {
    const account = this.account();
    if (account !== null) {
      this.adopt(account);
    }
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) {
      return;
    }

    // What is wrong is said beside the field, where the person is taken to: nothing is sent.
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    this.saving.set(true);
    this.failure.set(null);
    applyServerErrors(this.form, {});
    try {
      this.adopt(await firstValueFrom(this.api.save(this.input())));
      this.notifications.success('Your mail settings are saved.');
    } catch (error) {
      const refused = ApiError.from(error);
      if (isStaleMail(refused)) {
        // Somebody changed it since it was read: what is saved now is shown, and the person looks again.
        await this.reload(refused);
        return;
      }

      const unplaced = applyServerErrors(this.form, refused.fieldErrors);
      this.failure.set(Object.keys(refused.fieldErrors).length === 0 ? mailFailureText(refused) : unplaced.length > 0 ? unplaced.join(' ') : 'Nothing was saved. Look at what is marked below.');
    } finally {
      this.saving.set(false);
    }
  }

  protected async sendCode(): Promise<void> {
    if (this.codeBusy() || this.wait() > 0 || this.addressChanged()) {
      return;
    }

    this.codeBusy.set(true);
    this.codeFailure.set(null);
    try {
      await firstValueFrom(this.api.sendCode());
      await this.refresh();
      this.notifications.success(`A code was sent to ${this.account()?.address ?? 'you'}.`);
      afterNextRender(() => this.host.nativeElement.querySelector<HTMLInputElement>('form.confirm input')?.focus(), { injector: this.injector });
    } catch (error) {
      this.codeFailure.set(mailFailureText(error));
      if (OUT_OF_STEP_CODES.includes(ApiError.from(error).code) || isStaleMail(error)) {
        await this.refresh();
      }
    } finally {
      this.codeBusy.set(false);
    }
  }

  protected async confirm(): Promise<void> {
    const control = this.codeForm.controls.code;
    control.markAsTouched();
    if (!isCode(control.value)) {
      control.setErrors({ server: `The code is ${CODE_DIGITS} digits.` });
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    this.confirmBusy.set(true);
    this.codeFailure.set(null);
    try {
      this.setAccount(await firstValueFrom(this.api.confirm(control.value.trim())));
      control.reset('');
      this.notifications.success('Your address is confirmed.');
    } catch (error) {
      const refused = ApiError.from(error);
      const words = mailFailureText(refused);
      if (CODE_FIELD_CODES.includes(refused.code)) {
        // About the code that was typed: said beside it.
        control.setErrors({ server: words });
        focusFirstInvalid(this.host.nativeElement);
      } else {
        this.codeFailure.set(words);
      }
      if (OUT_OF_STEP_CODES.includes(refused.code) || isStaleMail(refused) || refused.code === 'mail.code_tries' || refused.code === 'mail.code_expired') {
        await this.refresh();
      }
    } finally {
      this.confirmBusy.set(false);
    }
  }

  protected async sendTest(): Promise<void> {
    if (this.testBusy() || this.dirty()) {
      return;
    }

    this.testBusy.set(true);
    this.testResult.set(null);
    try {
      await firstValueFrom(this.api.sendTest());
      this.testResult.set({ ok: true, text: `A test email was sent to ${this.account()?.address ?? 'you'}. Look in your inbox: it can take a moment to arrive.` });
    } catch (error) {
      this.testResult.set({ ok: false, text: mailFailureText(error) });
      if (needsMailSetup(error)) {
        await this.refresh();
      }
    } finally {
      this.testBusy.set(false);
    }
  }

  private input(): SaveMailAccountInput {
    const { address, senderName, username, password } = this.form.getRawValue();
    return {
      address: address.trim(),
      senderName: blankToNull(senderName),
      username: blankToNull(username),
      // Nothing typed keeps the one that is saved.
      password: password === '' ? null : password,
      version: this.account()?.version ?? null,
    };
  }

  /** What the server holds is what the page shows, and what a discard goes back to. */
  private adopt(account: MailAccount): void {
    this.setAccount(account);
    const value: FormValue = {
      address: account.address ?? account.suggestedAddress ?? '',
      senderName: account.senderName ?? '',
      username: account.username ?? '',
      password: '',
    };
    this.form.reset(value);
    this.baseline.set(value);
    this.codeForm.reset({ code: '' });
    this.failure.set(null);
    this.codeFailure.set(null);
    this.testResult.set(null);
  }

  /** Takes what the server holds, and leaves what the person has typed alone. */
  private setAccount(account: MailAccount): void {
    this.now.set(Date.now());
    this.account.set(account);
  }

  /** Reads the account again, without touching the form: a code that was sent changes the account (its version, and when a code may be asked for again). */
  private async refresh(): Promise<void> {
    try {
      this.setAccount(await firstValueFrom(this.api.get()));
    } catch {
      // What is on screen stays: the person can try again.
    }
  }

  /** The record was changed since it was read: shows what is saved now, and says so. */
  private async reload(refused: ApiError): Promise<void> {
    try {
      this.adopt(await firstValueFrom(this.api.get()));
      this.failure.set(mailFailureText(refused));
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    }
  }
}
