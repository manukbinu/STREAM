import { Component, afterNextRender, effect, inject, signal, viewChild } from '@angular/core';
import { FormsModule, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiError, AuthService, BrandingService, safeReturnUrl } from '@erp/core';
import { ThemeService, type ThemeMode } from '@erp/theme';
import { Alert, Button, Checkbox, PasswordInput, SegmentedControl, TextInput, type SegmentedOption } from '@erp/ui';
import { AuthBrand } from '../auth-brand/auth-brand';
import { AuthFrame } from '../auth-frame/auth-frame';

/** What the page says when a sign-in did not work. */
interface Failure {
  readonly message: string;
  /** The id of the request, for whoever the person asks for help: only for failures that are not their doing. */
  readonly reference?: string;
}

const THEME_OPTIONS: readonly SegmentedOption<ThemeMode>[] = [
  { value: 'light', label: 'Light', icon: 'sun' },
  { value: 'dark', label: 'Dark', icon: 'moon' },
  { value: 'system', label: 'Match my device', icon: 'monitor' },
];

/**
 * The sign-in page: the first thing anyone sees. The organization's own page (its background colour or picture, and its accent), one card with its logo,
 * name, headline and message, a username or email and a password (with show and hide), "remember me", and inline messages for everything that can go
 * wrong. The server's answer to a wrong password is always the
 * same ("the username or password is incorrect"), so the page never says which of the two was wrong.
 *
 * It does not navigate after signing in: it watches the session instead, which also covers somebody signing in from another tab.
 */
@Component({
  selector: 'erp-login-page',
  imports: [FormsModule, ReactiveFormsModule, Alert, AuthBrand, AuthFrame, Button, Checkbox, PasswordInput, SegmentedControl, TextInput],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class LoginPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly auth = inject(AuthService);
  protected readonly branding = inject(BrandingService);
  protected readonly theme = inject(ThemeService);

  protected readonly themeOptions = THEME_OPTIONS;
  protected readonly form = inject(NonNullableFormBuilder).group({
    usernameOrEmail: ['', [Validators.required, Validators.maxLength(256)]],
    password: ['', [Validators.required, Validators.maxLength(256)]],
    rememberMe: [false],
  });

  protected readonly submitting = signal(false);
  protected readonly failure = signal<Failure | null>(null);
  /** Why the person is here, when it was not their own doing: their session ended, or they signed out. */
  protected readonly notice = this.auth.notice;
  /** What the organization chose to say and show on this page (Settings, Login Page): the words, the pictures and the colours. */
  protected readonly loginPage = this.branding.loginPage;

  private readonly username = viewChild.required<TextInput>('username');
  private readonly password = viewChild.required<PasswordInput>('password');

  constructor() {
    afterNextRender(() => this.username().focus());

    // Signed in, here or in another tab: go on to where the person was heading.
    effect(() => {
      if (this.auth.isReady()) {
        void this.router.navigateByUrl(safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl')) ?? '/');
      }
    });
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) {
      return;
    }

    this.failure.set(null);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      (this.form.controls.usernameOrEmail.invalid ? this.username() : this.password()).focus();
      return;
    }

    this.auth.dismissNotice();
    this.submitting.set(true);
    const result = await this.auth.signIn(this.form.getRawValue());
    this.submitting.set(false);

    if (!result.ok) {
      this.failure.set(describe(result.error));
      // Keep who they are, lose what they typed in the secret field, and put them back in it.
      this.form.controls.password.reset('');
      this.password().focus();
    }
  }

  protected forgotPassword(): void {
    void this.router.navigateByUrl('/forgot-password');
  }

  protected setThemeMode(mode: ThemeMode): void {
    this.theme.setMode(mode);
  }
}

function describe(error: ApiError): Failure {
  if (error.code === 'rate_limited') {
    const wait = error.retryAfterSeconds;
    return { message: wait ? `Too many attempts. Try again in ${wait} ${wait === 1 ? 'second' : 'seconds'}.` : error.message };
  }

  // A wrong password is the person's to fix; anything else is the system's, and its reference may help whoever supports them.
  return error.code === 'auth.invalid_credentials' || error.status < 500 ? { message: error.message } : { message: error.message, reference: error.correlationId };
}
