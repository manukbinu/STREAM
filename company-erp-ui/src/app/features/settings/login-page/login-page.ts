import { Component, DestroyRef, ElementRef, computed, effect, inject, signal, type Signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError, BrandingService } from '@erp/core';
import { BACKGROUND_PRESETS, SIGN_IN_BRAND, ThemeService } from '@erp/theme';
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
  weightNote,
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

/** Where a picture is drawn from: the file that was chosen and is not saved yet (by an address the browser makes for it), else the picture the page has. */
function pictureUrl(file: Signal<File | null>, held: Signal<MediaAsset | null>): Signal<string | null> {
  const chosen = signal<string | null>(null);
  effect((onCleanup) => {
    const picked = file();
    const url = picked === null ? null : URL.createObjectURL(picked);
    chosen.set(url);
    if (url !== null) {
      onCleanup(() => URL.revokeObjectURL(url));
    }
  });
  return computed(() => chosen() ?? held()?.url ?? null);
}

const BACKGROUNDS: readonly ColorPreset[] = BACKGROUND_PRESETS.map((preset) => ({ name: preset.name, value: preset.seed }));

/**
 * Settings, Login page: what the sign-in side of the sign-in page says and shows (the product's side does not change): a logo and a background picture, a headline and a message, an accent colour and a background
 * colour, and a preview of the page made from all of it as it is typed. Nothing changes for anybody until the person saves.
 *
 *  - **The pictures** are checked here at once (what they are, how heavy, how many pixels), so that the person is told in a moment. A chosen one is a change like
 *    any other: the preview draws it, and Discard forgets it. Saving sends it first, in a request of its own (which puts it on the page in place of the one it
 *    had), and then saves the rest, naming it. The server decides, by reading the file: its words for a refusal appear beside the picture, and saving stops
 *    there. A removal is kept when the person saves too: and then the picture and its file are deleted for good.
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
  protected readonly builtInAccent = SIGN_IN_BRAND.accent;

  protected readonly status = signal<Status>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  /** What the server holds: what Discard goes back to, and what is saved. */
  private readonly saved = signal<LoginPageSettings | null>(null);
  /** The pictures the server has for the page, less the ones that were removed and not saved yet. */
  protected readonly logo = signal<MediaAsset | null>(null);
  protected readonly background = signal<MediaAsset | null>(null);
  protected readonly saving = signal(false);
  /** What the server said that no field could take. */
  protected readonly failure = signal<string | null>(null);

  protected readonly logoUpload = new Upload();
  protected readonly backgroundUpload = new Upload();
  protected readonly logoWeight = computed(() => weightNote(this.logo()?.size));
  protected readonly backgroundWeight = computed(() => weightNote(this.background()?.size));

  protected readonly form = new FormGroup({
    headline: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(HEADLINE_MAX)] }),
    message: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MESSAGE_MAX)] }),
    accentColor: new FormControl<string | null>(null),
    backgroundColor: new FormControl<string | null>(null),
    // A picture that was chosen and is not saved yet. Once it is sent the control is empty again (the picture is then the page's, which `currentUrl` shows).
    logoFile: new FormControl<File | null>(null),
    backgroundFile: new FormControl<File | null>(null),
  });

  private readonly values = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())), { requireSync: true });

  private readonly logoFile = computed(() => this.values().logoFile ?? null);
  private readonly backgroundFile = computed(() => this.values().backgroundFile ?? null);
  protected readonly logoPreview = pictureUrl(this.logoFile, this.logo);
  protected readonly backgroundPreview = pictureUrl(this.backgroundFile, this.background);

  protected readonly canEdit = computed(() => this.permissions.can(SETTINGS_PERMISSIONS.loginPage.edit));
  /** What would be sent now. */
  private readonly input = computed(() => {
    const { headline, message, accentColor, backgroundColor } = this.values();
    return inputOf({ headline: headline ?? '', message: message ?? '', accentColor: accentColor ?? null, backgroundColor: backgroundColor ?? null }, this.logo()?.id ?? null, this.background()?.id ?? null);
  });
  protected readonly dirty = computed(() => {
    const saved = this.saved();
    return saved !== null && (this.logoFile() !== null || this.backgroundFile() !== null || !sameLoginPage(this.input(), inputOfSettings(saved)));
  });
  protected readonly canSave = computed(() => this.canEdit() && this.dirty() && !this.saving());
  protected readonly accentNote = computed(() => {
    const used = adjustedAccent(this.input().accentColor, this.theme.resolvedTheme());
    return used === null ? undefined : `Shown as ${used}: the colour is moved a little, so that the words on buttons stay easy to read.`;
  });
  protected readonly saveStatus = computed(() => (this.dirty() ? 'You have changes that are not saved yet.' : 'Everything you see here is saved.'));

  constructor() {
    // What the server said about a picture was about the one that was chosen then.
    this.form.controls.logoFile.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.logoUpload.error.set(null));
    this.form.controls.backgroundFile.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.backgroundUpload.error.set(null));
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
      // The pictures first: the page can only name a picture the server has.
      if (!(await this.send('login-logo')) || !(await this.send('login-background'))) {
        this.failure.set('A picture could not be sent, so saving stopped there. Look at what is said beside it.');
        return;
      }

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

  /** Sends the picture that was chosen for one of the two places, if one was, in a request of its own. Says whether saving may go on. */
  private async send(purpose: MediaPurpose): Promise<boolean> {
    const logo = purpose === 'login-logo';
    const file = (logo ? this.form.controls.logoFile : this.form.controls.backgroundFile).value;
    if (file === null) {
      return true;
    }

    const upload = logo ? this.logoUpload : this.backgroundUpload;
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
      return true;
    } catch (error) {
      upload.error.set(uploadErrorText(ApiError.from(error), purpose));
      return false;
    } finally {
      upload.busy.set(false);
    }
  }

  /** The server has taken a picture: it is on the sign-in page already, in place of the one it had, so it is the page's, saved or not. */
  private took(media: MediaAsset): void {
    if (media.purpose === 'login-logo') {
      this.logo.set(media);
      this.saved.update((saved) => (saved === null ? saved : { ...saved, logoAssetId: media.id, logo: media }));
      this.form.controls.logoFile.setValue(null);
    } else {
      this.background.set(media);
      this.saved.update((saved) => (saved === null ? saved : { ...saved, backgroundAssetId: media.id, background: media }));
      this.form.controls.backgroundFile.setValue(null);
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
