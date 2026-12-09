import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { UserPasswordDialog, type UserPasswordData } from './user-password-dialog';
import { UsersApi } from './users-api';

describe('UserPasswordDialog', () => {
  const resetPassword = vi.fn();

  beforeEach(() => {
    resetPassword.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: UsersApi, useValue: { resetPassword } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<UserPasswordDialog, unknown, UserPasswordData>(UserPasswordDialog, {
      title: 'Reset password',
      mode: 'edit',
      size: 'sm',
      data: { id: 7, name: 'Ada Lovelace' },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('says what is about to happen to whom, and asks for the new password', async () => {
    await open();

    expect(textOf(dialog())).toContain('Give Ada Lovelace a temporary password');
    expect(textOf(dialog())).toContain('must choose their own password');

    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('New password is required.'));
    expect(resetPassword).not.toHaveBeenCalled();
  });

  it('sets the password and says so', async () => {
    resetPassword.mockReturnValue(of(undefined));
    const ref = await open();

    typeInto(fieldByLabel(dialog(), 'New password'), 'a temporary password 1');
    buttonByName(dialog(), 'Save').click();

    await lastValueFrom(ref.closed, { defaultValue: undefined });
    expect(resetPassword).toHaveBeenCalledExactlyOnceWith(7, 'a temporary password 1');
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)[0]).toContain('Password reset.');
  });

  it('puts what the password policy says beside the password', async () => {
    resetPassword.mockReturnValue(throwError(() => new ApiError(400, 'validation_failed', 'The password is not acceptable.', { newPassword: ['Use at least 10 characters.'] })));
    await open();
    typeInto(fieldByLabel(dialog(), 'New password'), 'short');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Use at least 10 characters.'));
  });

  it('has nothing an accessibility check can fault', async () => {
    await open();

    await expectNoAxeViolations(dialog());
  });
});
