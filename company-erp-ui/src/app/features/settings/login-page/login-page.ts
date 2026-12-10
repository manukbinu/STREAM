import { Component, DestroyRef, ElementRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError, BrandingService } from '@erp/core';
import { BACKGROUND_PRESETS, BUILT_IN_SEEDS, ThemeService } from '@erp/theme';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  ColorPicker,
  FormActions,
  FormGrid,
  FormSpan,
  ImageUpload,
  NotificationService,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  SaveButton,
  Skeleton,
  TextInput,
  Textarea,
  applyServerErrors,
  focusFirstInvalid,
  type ColorPreset,
} from '@erp/ui';
import { firstValueFrom, startWith } from 'rxjs';
import { SettingsApi } from '../settings-api';
import type { LoginPageSettings, MediaAsset, MediaPurpose } from '../settings-models';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import {
  BACKGROUND_LIMITS,
  HEADLINE_MAX,
  LOGO_LIMITS,
  MESSAGE_MAX,
  adjustedAccent,
  inputOf,
  inputOfSettings,
  sameLoginPage,
  uploadErrorText,
} from './login-page-form';
import { SignInPreview } from './sign-in-preview';

type Status = 'loading' | 'ready' | 'error';

/** What one of the two uploads is doing, for the words beside it. */
class Upload {
  readonly busy = signal(false);
  /** How much of the file has gone, from 0 to 1. */
  readonly progress = signal(0);
  /** What the file is called, while it is being sent. */
  readonly name = signal<string | null>(null);
  /** Why the server did not take it, in its own words. */
  readonly error = signal<string | null>(null);
  readonly sending = computed(() => (this.busy() ? `Sending ${this.name() ?? 'the picture'}: ${Math.round(this.progress() * 100)}%` : ''));
}

const BACKGROUNDS: readonly ColorPreset[] = BACKGROUND_PRESETS.map((preset) => ({ name: preset.name, value: preset.seed }));

/**
 * Settings, Login page: what the sign-in page says and shows: a logo and a background picture (each is sent as soon as it is chosen, in a request of its own,
 * and is on the sign-in page at once, in place of the one it had), a headline and a message, an accent colour and a background colour, and a preview of the page
 * made from all of it as it is typed. What is not a picture is kept when the person saves, and replaces the whole page.
 *
 *  - **The pictures** are checked here at once (what they are, how heavy, how many pixels), so that the person is told in a moment; the server decides, by reading
 *    the file, and its words for a refusal appear beside the picture. Removing a picture is kept, like the words, when the person saves: and then the picture and
 *    its file are deleted for good.
 *  - **The accent** is not used as it is: the engine moves it only as far as is needed for the words on buttons to be read, and the page and the preview are shown
 *    with that colour, which the colour's own words say. The card has a surface of its own, so what is written on it reads on any colour or picture behind it.
 *  - Leaving with words or colours that were not saved asks first.
 */
@Component({
  selector: 'erp-login-page-settings-page',
  imports: [Alert, Button, CancelButton, Card, ColorPicker, FormActions, FormGrid, FormSpan, ImageUpload, Page, PageHeader, ReactiveFormsModule, SaveButton, Skeleton, SignInPreview, TextInput, Textarea],
  templateUrl: './login-page.html',
  styleUrl: './login-page.scss',
})
export class LoginPageSettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly branding = inject(BrandingService);
  private readonly theme = inject(ThemeService);
  private readonly notifications = inject(NotificationService);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly headlineMax = HEADLINE_MAX;
  protected readonly messageMax = MESSAGE_MAX;
  protected readonly logoLimits = LOGO_LIMITS;
  protected readonly backgroundLimits = BACKGROUND_LIMITS;
  protected readonly backgrounds = BACKGROUNDS;
  /** The colour the buttons are when the organization chose none: the swatch shows it meanwhile. */
  protected readonly builtInAccent = BUILT_IN_SEEDS.primary;
  protected readonly displayName = this.branding.displayName;

  protected readonly status = signal<Status>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  /** What the server holds: what Discard goes back to, and what is saved. */
  private readonly saved = signal<LoginPageSettings | null>(null);
  /** The pictures the page has now: a removal is not kept until the person saves, a picture that was sent is on the page at once. */
  protected readonly logo = signal<MediaAsset | null>(null);
  protected readonly background = signal<MediaAsset | null>(null);
  protected readonly saving = signal(false);
  /** What the server said that no field could take. */
  protected readonly failure = signal<string | null>(null);

  protected readonly logoUpload = new Upload();
  protected readonly backgroundUpload = new Upload();

  protected readonly form = new FormGroup({
    headline: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(HEADLINE_MAX)] }),
    message: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MESSAGE_MAX)] }),
    accentColor: new FormControl<string | null>(null),
    backgroundColor: new FormControl<string | null>(null),
    // What is chosen to be sent: it is sent at once, and the control is empty again (the picture is then the page's, which `currentUrl` shows).
    logoFile: new FormControl<File | null>(null),
    backgroundFile: new FormControl<File | null>(null),
  });

  private readonly values = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())), { requireSync: true });

  protected readonly canEdit = computed(() => this.permissions.can(SETTINGS_PERMISSIONS.loginPage.edit));
  /** What would be sent now. */
  private readonly input = computed(() => {
    const { headline, message, accentColor, backgroundColor } = this.values();
    return inputOf({ headline: headline ?? '', message: message ?? '', accentColor: accentColor ?? null, backgroundColor: backgroundColor ?? null }, this.logo()?.id ?? null, this.background()?.id ?? null);
  });
  protected readonly dirty = computed(() => {
    const saved = this.saved();
    return saved !== null && !sameLoginPage(this.input(), inputOfSettings(saved));
  });
  protected readonly uploading = computed(() => this.logoUpload.busy() || this.backgroundUpload.busy());
  protected readonly canSave = computed(() => this.canEdit() && this.dirty() && !this.saving() && !this.uploading());
  protected readonly accentNote = computed(() => {
    const used = adjustedAccent(this.input().accentColor, this.theme.resolvedTheme());
    return used === null ? undefined : `Shown as ${used}: the colour is moved a little, so that the words on buttons stay easy to read.`;
  });
  protected readonly saveStatus = computed(() => (this.dirty() ? 'You have changes that are not saved yet.' : 'Everything you see here is saved.'));

  constructor() {
    this.form.controls.logoFile.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((file) => this.chosen('login-logo', file));
    this.form.controls.backgroundFile.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((file) => this.chosen('login-background', file));
    void this.load();
  }

  /** The screen is asked about before the person leaves it (`unsavedChangesGuard`). */
  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && this.dirty();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    this.loadFailure.set(null);
    try {
      this.adopt(await firstValueFrom(this.api.loginPage()));
      this.status.set('ready');
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  protected removeLogo(): void {
    this.logo.set(null);
    this.logoUpload.error.set(null);
  }

  protected removeBackground(): void {
    this.background.set(null);
    this.backgroundUpload.error.set(null);
  }

  /** What the server holds is what the page shows, and what a discard goes back to. */
  protected discard(): void {
    const saved = this.saved();
    if (saved !== null) {
      this.adopt(saved);
    }
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) {
      return;
    }

    // What is wrong with the words is said beside them, where the person is taken to: nothing is sent.
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    this.saving.set(true);
    this.failure.set(null);
    applyServerErrors(this.form, {});
    try {
      const kept = await firstValueFrom(this.api.saveLoginPage(this.input()));
      this.adopt(kept);
      this.branding.reload();
      this.notifications.success('The login page was saved.');
    } catch (error) {
      const refused = ApiError.from(error);
      const unplaced = applyServerErrors(this.form, refused.fieldErrors);
      this.failure.set(Object.keys(refused.fieldErrors).length === 0 ? refused.message : unplaced.length > 0 ? unplaced.join(' ') : 'Nothing was saved. Look at what is marked below.');
    } finally {
      this.saving.set(false);
    }
  }

  /**
   * A picture was chosen, and has passed the check made here. The control does not keep it: what is sent is the page's picture when the server has it, and
   * until then the control shows the one the page has, with the sending said beside it. (It would otherwise be drawn from the browser's own copy of the
   * file, an address that a content security policy which allows only this site's pictures refuses.)
   */
  private chosen(purpose: MediaPurpose, file: File | null): void {
    if (file === null) {
      return;
    }

    (purpose === 'login-logo' ? this.form.controls.logoFile : this.form.controls.backgroundFile).setValue(null);
    void this.send(purpose, file);
  }

  /** Sends a picture the person chose, in a request of its own. It is on the page when the server has taken it. */
  private async send(purpose: MediaPurpose, file: File): Promise<void> {
    const upload = purpose === 'login-logo' ? this.logoUpload : this.backgroundUpload;
    upload.error.set(null);
    upload.name.set(file.name);
    upload.progress.set(0);
    upload.busy.set(true);

    try {
      await new Promise<void>((resolve, reject) => {
        this.api.uploadMedia(purpose, file).subscribe({
          next: (event) => (event.kind === 'progress' ? upload.progress.set(event.fraction) : this.took(event.media)),
          error: reject,
          complete: resolve,
        });
      });
    } catch (error) {
      upload.error.set(uploadErrorText(ApiError.from(error), purpose));
    } finally {
      upload.busy.set(false);
    }
  }

  /** The server has taken a picture: it is on the sign-in page already, in place of the one it had, so it is the page's, saved or not. */
  private took(media: MediaAsset): void {
    if (media.purpose === 'login-logo') {
      this.logo.set(media);
      this.saved.update((saved) => (saved === null ? saved : { ...saved, logoAssetId: media.id, logo: media }));
    } else {
      this.background.set(media);
      this.saved.update((saved) => (saved === null ? saved : { ...saved, backgroundAssetId: media.id, background: media }));
    }
    this.branding.reload();
  }

  private adopt(settings: LoginPageSettings): void {
    this.saved.set(settings);
    this.logo.set(settings.logo);
    this.background.set(settings.background);
    this.form.reset({
      headline: settings.headline ?? '',
      message: settings.message ?? '',
      accentColor: settings.accentColor,
      backgroundColor: settings.backgroundColor,
      logoFile: null,
      backgroundFile: null,
    });
    this.failure.set(null);
  }
}
