import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { DescriptionItem, DescriptionList, FormModal, FormSection, PERMISSION_CHECKER, PasswordInput, Tab, TabContent, Tabs, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { saveRecord, textOrNull } from '../data/save-result';
import { requiredText, trimmed } from '../data/validators';
import { UserActivityTab } from '../activity-log/user-activity-tab';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { companiesWithoutBranches, isAccessChanged, toSaveAccess, type AccessValue } from './user-access';
import { UserAccessTab } from './user-access-tab';
import { UserPermissionsTab } from './user-permissions-tab';
import type { UserAccess, UserDetail } from './user-models';
import { UsersApi } from './users-api';

const USERNAME_PATTERN = /^[^\p{Cc}]+$/u;

/** A way to say "this call failed for a reason that belongs to no field" while part of the save has already been done. */
const partlyDone = (done: string, reason: string): FormSaveResult<UserDetail> => ({ ok: false, message: `${done} ${reason}` });

/**
 * A person: opened in the record modal to add, change or look at one (docs/adr/0015). Adding asks for who they are and a first password they
 * must replace. Changing and looking have up to four tabs: **Profile** (who they are, what state the account is in), **Roles and access** (what they
 * may do and where, which has a permission of its own), **Permissions** (what they have been given or refused directly, apart from their roles, and
 * what they may do in the end) and **Activity** (what they did, read from the activity log: for a person who may read it). One Save does what changed
 * in the first two: the profile first, then the access, each with the version the last answer gave; if the second fails, the first is already kept and
 * the message says so. The third is not part of Save: each rule is added or taken away at once, and does not move the person's version. Neither is the
 * fourth: it only reads.
 */
@Component({
  selector: 'erp-user-form',
  imports: [ReactiveFormsModule, DatePipe, DescriptionItem, DescriptionList, FormModal, FormSection, PasswordInput, Tab, TabContent, Tabs, TextInput, UserAccessTab, UserActivityTab, UserPermissionsTab],
  templateUrl: './user-form.html',
})
export class UserForm {
  private readonly api = inject(UsersApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly route = inject(ActivatedRoute);
  protected readonly context = injectRecordModal<UserDetail, UserDetail>();

  protected readonly creating = this.context.mode === 'create';
  protected readonly viewing = this.context.mode === 'view';
  protected readonly record = this.context.record;
  protected readonly successMessage = this.creating ? 'User added. Open their roles and access to give them something to do.' : 'User saved.';

  protected readonly canEditProfile = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.user.edit));
  protected readonly canViewAccess = computed(() => !this.creating && this.permissions.can(ADMINISTRATION_PERMISSIONS.userAccess.view));
  protected readonly canEditAccess = computed(() => !this.viewing && this.permissions.can(ADMINISTRATION_PERMISSIONS.userAccess.edit));
  /** What the person did is read from the activity log, and is for a person who may read it. */
  protected readonly canViewActivity = computed(() => !this.creating && this.permissions.can(ADMINISTRATION_PERMISSIONS.activityLog.view));
  /** The view offers Edit to a person who may change either half. */
  protected readonly canEdit = computed(() => this.canEditProfile() || this.permissions.can(ADMINISTRATION_PERMISSIONS.userAccess.edit));

  /** The tab that is shown: `?tab=access` asks for the second, `?tab=permissions` for the third, `?tab=activity` for the fourth. */
  protected readonly tab = signal<string | null>(['access', 'permissions', 'activity'].includes(this.route.snapshot.queryParamMap.get('tab') ?? '') ? this.route.snapshot.queryParamMap.get('tab') : 'profile');

  protected readonly profile = new FormGroup({
    username: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100), trimmed(Validators.pattern(USERNAME_PATTERN))] }),
    displayName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(254), trimmed(Validators.email)] }),
    ...(this.creating ? { password: new FormControl('', { nonNullable: true, validators: [requiredText] }) } : {}),
  });
  /** Filled by the access tab when it has its data. */
  protected readonly accessGroup = new FormGroup({});
  protected readonly form = new FormGroup({ profile: this.profile, access: this.accessGroup });

  private access: UserAccess | null = null;
  /** The version of the person's row after the last thing this form saved: what the next call must carry. */
  private version = this.context.record?.version ?? 0;

  constructor() {
    const user = this.context.record;
    if (user !== null) {
      this.profile.patchValue({ username: user.username, displayName: user.displayName, email: user.email ?? '' });
      // A username is who the person is to the sign-in page and to the history of what they did: it is shown, and it does not change.
      this.profile.controls.username.disable();
      if (!this.viewing && !this.canEditProfile()) {
        this.profile.controls.displayName.disable();
        this.profile.controls.email.disable();
      }
    }
  }

  protected accessLoaded(access: UserAccess): void {
    this.access = access;
  }

  protected readonly save = async (): Promise<FormSaveResult<UserDetail>> => {
    const value = this.profile.getRawValue();
    const user = this.context.record;

    if (user === null) {
      return saveRecord(
        this.api.create({
          username: value.username.trim(),
          displayName: value.displayName.trim(),
          email: textOrNull(value.email),
          password: (value as { password: string }).password,
        }),
        { 'user.username_taken': 'username', 'user.email_in_use': 'email' },
      );
    }

    let detail: UserDetail = user;
    if (this.profile.dirty) {
      const saved = await saveRecord(this.api.update(user.id, { displayName: value.displayName.trim(), email: textOrNull(value.email), version: this.version }), {
        'user.email_in_use': 'email',
      });
      if (!saved.ok) {
        return saved;
      }
      detail = saved.value as UserDetail;
      this.version = detail.version;
      this.profile.markAsPristine();
    }

    if (this.access !== null && this.accessGroup.dirty && this.canEditAccess()) {
      const wanted = this.accessGroup.getRawValue() as AccessValue;
      if (!isAccessChanged(this.access, wanted)) {
        this.accessGroup.markAsPristine();
      } else {
        const missing = companiesWithoutBranches(this.access, wanted);
        if (missing.length > 0) {
          this.tab.set('access');
          return { ok: false, message: `Choose at least one branch, or all of them, for ${missing.map((company) => company.name).join(', ')}.` };
        }

        // The access is saved against the version the profile just left, which is the row it is a part of.
        const request = { ...toSaveAccess(this.access, wanted), version: this.version };
        const saved = await saveRecord(this.api.saveAccess(user.id, request));
        if (!saved.ok) {
          return detail === user ? saved : partlyDone('The details were saved, but the roles and access were not.', saved.message ?? 'Try again.');
        }
        this.version = (saved.value as UserAccess).version;
        this.accessGroup.markAsPristine();
        detail = { ...detail, version: this.version };
      }
    }

    return { ok: true, value: detail };
  };
}
