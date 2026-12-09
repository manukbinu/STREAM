import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { FormModal, FormSection, PasswordInput, injectModal, type FormSaveResult } from '@erp/ui';
import { saveRecord } from '../data/save-result';
import { requiredText } from '../data/validators';
import { UsersApi } from './users-api';

/** What the dialog is opened with. */
export interface UserPasswordData {
  readonly id: number;
  /** The person's name, for the sentence that says what is about to happen. */
  readonly name: string;
}

/**
 * Sets a new password for another person, because they forgot theirs or an administrator is making an account ready for them. The password is
 * temporary: every session of theirs ends and they must choose their own when they next sign in. The server holds the password to its policy
 * and says in words what it needs; those words appear beside the field.
 */
@Component({
  selector: 'erp-user-password-dialog',
  imports: [ReactiveFormsModule, FormModal, FormSection, PasswordInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" successMessage="Password reset. They must choose their own at the next sign-in.">
      <erp-form-section
        heading="Temporary password"
        [description]="'Give ' + data.name + ' a temporary password. Every session of theirs ends, and they must choose their own password when they next sign in.'"
      >
        <erp-password-input label="New password" formControlName="newPassword" required autocomplete="new-password" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
export class UserPasswordDialog {
  private readonly api = inject(UsersApi);
  protected readonly data = injectModal<UserPasswordData>().data;

  protected readonly form = new FormGroup({ newPassword: new FormControl('', { nonNullable: true, validators: [requiredText] }) });

  protected readonly save = (value: { newPassword: string }): Promise<FormSaveResult> => saveRecord(this.api.resetPassword(this.data.id, value.newPassword));
}
