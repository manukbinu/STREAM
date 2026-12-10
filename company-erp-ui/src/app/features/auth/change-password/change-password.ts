import { NgOptimizedImage } from '@angular/common';
import { Component, DestroyRef, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, Validators, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService, BrandingService, safeReturnUrl } from '@erp/core';
import { Alert, Button, Icon, NotificationService, PasswordInput, applyServerErrors } from '@erp/ui';
import { AuthFrame } from '../auth-frame/auth-frame';

/** The confirmation must be the same as the field it confirms. */
const sameAs =
  (otherName: string): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null =>
    control.parent?.get(otherName)?.value === control.value ? null : { mismatch: true };

/**
 * Choosing a new password. Two reasons to be here:
 *  - an administrator asked for it (`forced`): nothing else works until it is done, so the page offers sign out instead of cancel;
 *  - the person chose to, from the user menu.
 * Either way the server decides what an acceptable password is; its messages are shown beside the field they are about.
 * Changing the password signs the person out of every other device and leaves this one signed in.
 */
@Component({
  selector: 'erp-change-password-page',
  imports: [ReactiveFormsModule, NgOptimizedImage, Alert, AuthFrame, Button, Icon, PasswordInput],
  templateUrl: './change-password.html',
  styleUrl: './change-password.scss',
})
export class ChangePasswordPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notifications = inject(NotificationService);
  protected readonly auth = inject(AuthService);
  protected readonly branding = inject(BrandingService);

  /** Decided on arrival: once the password is changed the requirement is lifted, but this page is still saying goodbye. */
  protected readonly forced = this.auth.mustChangePassword();

  protected readonly form = inject(NonNullableFormBuilder).group({
    currentPassword: ['', [Validators.required, Validators.maxLength(256)]],
    newPassword: ['', [Validators.required, Validators.maxLength(256)]],
    confirmPassword: ['', [Validators.required, sameAs('newPassword')]],
  });

  protected readonly submitting = signal(false);
  /** What the server said that no field could take. */
  protected readonly failures = signal<readonly string[]>([]);

  private readonly current = viewChild.required<PasswordInput>('current');
  private readonly next = viewChild.required<PasswordInput>('next');
  private readonly confirm = viewChild.required<PasswordInput>('confirm');

  constructor() {
    afterNextRender(() => this.current().focus());

    // The confirmation is wrong the moment the password above it changes, not only when it is edited itself.
    this.form.controls.newPassword.valueChanges
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => this.form.controls.confirmPassword.updateValueAndValidity());
  }

  private get destination(): string {
    return safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl')) ?? '/';
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) {
      return;
    }

    this.failures.set([]);
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.firstInvalid()?.focus();
      return;
    }

    this.submitting.set(true);
    const { currentPassword, newPassword } = this.form.getRawValue();
    const result = await this.auth.changePassword(currentPassword, newPassword);
    this.submitting.set(false);

    if (result.ok) {
      this.notifications.success('Your password was changed.');
      await this.router.navigateByUrl(this.destination);
      return;
    }

    // Field messages go beside their fields. Whatever no field could take is said above the form; and a failure that was never about a
    // field (the server is away, too many attempts) is said there too.
    const { fieldErrors, message } = result.error;
    const unplaced = applyServerErrors(this.form, fieldErrors);
    this.failures.set(unplaced.length > 0 ? unplaced : Object.keys(fieldErrors).length === 0 ? [message] : []);
    this.firstInvalid()?.focus();
  }

  protected cancel(): void {
    void this.router.navigateByUrl(this.destination);
  }

  protected signOut(): void {
    void this.auth.signOut();
  }

  private firstInvalid(): PasswordInput | undefined {
    const { currentPassword, newPassword, confirmPassword } = this.form.controls;
    return currentPassword.invalid ? this.current() : newPassword.invalid ? this.next() : confirmPassword.invalid ? this.confirm() : undefined;
  }
}
