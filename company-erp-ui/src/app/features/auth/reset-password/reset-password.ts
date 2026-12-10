import { Component, DestroyRef, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService, BrandingService } from '@erp/core';
import { Alert, Button, NotificationService, PasswordInput, applyServerErrors } from '@erp/ui';
import { AuthBrand } from '../auth-brand/auth-brand';
import { AuthFrame } from '../auth-frame/auth-frame';
import { sameAs } from '../same-as';

/**
 * Choosing a new password from the link in an email. The link carries its token after `#`, which the browser never sends to a server. The server decides
 * whether the link still works (once, and for a short while) and whether the password will do.
 */
@Component({
  selector: 'erp-reset-password-page',
  imports: [ReactiveFormsModule, Alert, AuthBrand, AuthFrame, Button, PasswordInput],
  templateUrl: './reset-password.html',
  styleUrl: './reset-password.scss',
})
export class ResetPasswordPage {
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  protected readonly branding = inject(BrandingService);

  private readonly token = new URLSearchParams(inject(ActivatedRoute).snapshot.fragment ?? '').get('token');

  protected readonly form = inject(NonNullableFormBuilder).group({
    newPassword: ['', [Validators.required, Validators.maxLength(256)]],
    confirmPassword: ['', [Validators.required, sameAs('newPassword')]],
  });

  /** There is no token, or the server said the one there is no longer works: all that is left is to ask for another. */
  protected readonly linkInvalid = signal(!this.token);
  protected readonly submitting = signal(false);
  protected readonly failures = signal<readonly string[]>([]);

  private readonly next = viewChild<PasswordInput>('next');
  private readonly confirm = viewChild<PasswordInput>('confirm');

  constructor() {
    afterNextRender(() => this.next()?.focus());

    this.form.controls.newPassword.valueChanges
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => this.form.controls.confirmPassword.updateValueAndValidity());
  }

  protected async submit(): Promise<void> {
    if (this.submitting() || !this.token) {
      return;
    }

    this.failures.set([]);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.focusFirstInvalid();
      return;
    }

    this.submitting.set(true);
    const result = await this.auth.resetPassword(this.token, this.form.getRawValue().newPassword);

    if (result.ok) {
      // Every session of this person has ended on the server; one held by this browser ends here too.
      await this.auth.signOut();
      this.notifications.success('Your password was changed. Sign in with the new one.');
      await this.router.navigateByUrl('/login');
      return;
    }

    this.submitting.set(false);
    const { code, fieldErrors, message } = result.error;
    if (code === 'auth.reset_link_invalid') {
      this.linkInvalid.set(true);
      return;
    }

    const unplaced = applyServerErrors(this.form, fieldErrors);
    this.failures.set(unplaced.length > 0 ? unplaced : Object.keys(fieldErrors).length === 0 ? [message] : []);
    this.focusFirstInvalid();
  }

  protected askAgain(): void {
    void this.router.navigateByUrl('/forgot-password');
  }

  protected backToSignIn(): void {
    void this.router.navigateByUrl('/login');
  }

  private focusFirstInvalid(): void {
    const { newPassword, confirmPassword } = this.form.controls;
    (newPassword.invalid ? this.next() : confirmPassword.invalid ? this.confirm() : undefined)?.focus();
  }
}
