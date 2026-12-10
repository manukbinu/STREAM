import { Component, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService, BrandingService } from '@erp/core';
import { Alert, Button, TextInput } from '@erp/ui';
import { AuthBrand } from '../auth-brand/auth-brand';
import { AuthFrame } from '../auth-frame/auth-frame';

/**
 * Asking for a link to reset a forgotten password. What it says afterwards is the same whether or not the name or address is anybody's, because the
 * server does not tell: otherwise this page could be used to find out who has an account.
 */
@Component({
  selector: 'erp-forgot-password-page',
  imports: [ReactiveFormsModule, Alert, AuthBrand, AuthFrame, Button, TextInput],
  templateUrl: './forgot-password.html',
  styleUrl: './forgot-password.scss',
})
export class ForgotPasswordPage {
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  protected readonly branding = inject(BrandingService);

  protected readonly form = inject(NonNullableFormBuilder).group({
    usernameOrEmail: ['', [Validators.required, Validators.maxLength(256)]],
  });

  protected readonly submitting = signal(false);
  protected readonly sent = signal(false);
  protected readonly failure = signal<string | null>(null);

  private readonly username = viewChild<TextInput>('username');

  constructor() {
    afterNextRender(() => this.username()?.focus());
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) {
      return;
    }

    this.failure.set(null);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.username()?.focus();
      return;
    }

    this.submitting.set(true);
    const result = await this.auth.requestPasswordReset(this.form.getRawValue().usernameOrEmail);
    this.submitting.set(false);

    if (result.ok) {
      this.sent.set(true);
    } else {
      this.failure.set(result.error.message);
    }
  }

  protected backToSignIn(): void {
    void this.router.navigateByUrl('/login');
  }
}
