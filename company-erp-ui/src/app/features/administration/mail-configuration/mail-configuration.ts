import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '@erp/core';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  Checkbox,
  FormActions,
  FormGrid,
  FormSpan,
  NotificationService,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  PasswordInput,
  RadioGroup,
  SaveButton,
  Skeleton,
  TextInput,
  Textarea,
  applyServerErrors,
  type RadioOption,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { MailConfigurationApi, type MailConfiguration, type MailMethod } from './mail-configuration-api';

type Status = 'loading' | 'ready' | 'error';

const METHODS: readonly RadioOption<MailMethod>[] = [
  { value: 'smtp', label: 'Mail server (SMTP)', description: 'Gmail, or any mail server that takes a user name and password.' },
  { value: 'microsoft365', label: 'Microsoft 365', description: 'Company Outlook. Uses an app registration, not a mailbox password.' },
];

/**
 * Administration, Mail configuration: how the system sends its automated email, and what the password-reset message says. A saved password or client secret
 * is never shown; leaving its field empty keeps it. A test email is sent with what is saved, so it is offered once there is nothing left unsaved.
 */
@Component({
  selector: 'erp-mail-configuration-page',
  imports: [
    FormsModule,
    ReactiveFormsModule,
    Alert,
    Button,
    CancelButton,
    Card,
    Checkbox,
    FormActions,
    FormGrid,
    FormSpan,
    Page,
    PageHeader,
    PasswordInput,
    RadioGroup,
    SaveButton,
    Skeleton,
    TextInput,
    Textarea,
  ],
  templateUrl: './mail-configuration.html',
  styleUrl: './mail-configuration.scss',
})
export class MailConfigurationPage {
  private readonly api = inject(MailConfigurationApi);
  private readonly notifications = inject(NotificationService);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly builder = inject(NonNullableFormBuilder);

  protected readonly methods = METHODS;
  protected readonly form = this.builder.group({
    isEnabled: [false],
    method: ['smtp' as MailMethod],
    senderAddress: ['', [Validators.email, Validators.maxLength(254)]],
    senderName: ['', Validators.maxLength(100)],
    host: ['', Validators.maxLength(253)],
    port: ['587', [Validators.required, Validators.pattern(/^\d{1,5}$/)]],
    useTls: [true],
    username: ['', Validators.maxLength(254)],
    password: ['', Validators.maxLength(512)],
    tenantId: ['', Validators.maxLength(100)],
    clientId: ['', Validators.maxLength(100)],
    clientSecret: ['', Validators.maxLength(512)],
    resetSubject: ['', [Validators.required, Validators.maxLength(200)]],
    resetBody: ['', [Validators.required, Validators.maxLength(4000)]],
  });

  protected readonly status = signal<Status>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  protected readonly saved = signal<MailConfiguration | null>(null);
  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);

  protected readonly testAddress = signal('');
  protected readonly testing = signal(false);
  protected readonly testResult = signal<{ readonly ok: boolean; readonly message: string } | null>(null);

  protected readonly canEdit = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.mailConfiguration.edit));
  private readonly changes = toSignal(this.form.valueChanges);
  protected readonly method = computed(() => {
    this.changes();
    return this.form.controls.method.value;
  });
  protected readonly dirty = computed(() => {
    this.changes();
    this.saved();
    return this.form.dirty;
  });

  constructor() {
    void this.load();
  }

  /** Asked before the person leaves the screen. */
  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && this.form.dirty;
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

  protected discard(): void {
    const saved = this.saved();
    if (saved) {
      this.adopt(saved);
    }
  }

  protected useOriginalMessage(): void {
    const saved = this.saved();
    if (saved) {
      this.form.patchValue({ resetSubject: saved.defaultResetSubject, resetBody: saved.defaultResetBody });
      this.form.controls.resetSubject.markAsDirty();
      this.form.controls.resetBody.markAsDirty();
      this.form.updateValueAndValidity();
    }
  }

  protected async save(): Promise<void> {
    if (this.saving() || !this.canEdit()) {
      return;
    }

    this.failure.set(null);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.failure.set('Look at the fields marked below.');
      return;
    }

    const value = this.form.getRawValue();
    this.saving.set(true);
    try {
      const kept = await firstValueFrom(
        this.api.save({
          ...value,
          port: Number(value.port),
          password: value.password || null,
          clientSecret: value.clientSecret || null,
          version: this.saved()?.version ?? null,
        }),
      );
      this.adopt(kept);
      this.notifications.success('The mail configuration was saved.');
    } catch (error) {
      const refused = ApiError.from(error);
      const unplaced = applyServerErrors(this.form, refused.fieldErrors);
      this.failure.set(Object.keys(refused.fieldErrors).length === 0 ? refused.message : unplaced.join(' ') || 'Look at the fields marked below.');
    } finally {
      this.saving.set(false);
    }
  }

  protected async sendTest(): Promise<void> {
    const to = this.testAddress().trim();
    if (!to || this.testing() || this.dirty()) {
      return;
    }

    this.testing.set(true);
    this.testResult.set(null);
    try {
      await firstValueFrom(this.api.sendTest(to));
      this.testResult.set({ ok: true, message: `A test email was sent to ${to}. Check the inbox and the spam folder.` });
    } catch (error) {
      const refused = ApiError.from(error);
      this.testResult.set({ ok: false, message: Object.values(refused.fieldErrors).flat().join(' ') || refused.message });
    } finally {
      this.testing.set(false);
    }
  }

  private adopt(configuration: MailConfiguration): void {
    this.form.reset({
      isEnabled: configuration.isEnabled,
      method: configuration.method,
      senderAddress: configuration.senderAddress ?? '',
      senderName: configuration.senderName ?? '',
      host: configuration.host ?? '',
      port: String(configuration.port),
      useTls: configuration.useTls,
      username: configuration.username ?? '',
      password: '',
      tenantId: configuration.tenantId ?? '',
      clientId: configuration.clientId ?? '',
      clientSecret: '',
      resetSubject: configuration.resetSubject,
      resetBody: configuration.resetBody,
    });
    if (!this.canEdit()) {
      this.form.disable();
    }
    this.saved.set(configuration);
    this.failure.set(null);
    this.testResult.set(null);
  }
}
