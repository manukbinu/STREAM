import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Button, Checkbox, FormModal, FormSection, PERMISSION_CHECKER, RecordModals, Tab, TabContent, Tabs, TextInput, Textarea, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { saveRecord, textOrNull } from '../data/save-result';
import { requiredText, trimmed } from '../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import type { RoleDetail } from './role-models';
import { RolePeopleTab } from './role-people-tab';
import { rolePermissionsModal } from './role-permissions-modal';
import { RolesApi } from './roles-api';

/** Lower-case letters, digits and hyphens: what the server accepts for a role's code. */
const CODE_PATTERN = /^[a-z0-9-]+$/;

/**
 * A role: a name that people are given, and what it is for. Adding one asks for those. An existing role has two tabs: **Details** (the name,
 * what it is for, whether it is on) and **People** (who holds it, changed at once and apart from Save). What a role allows is chosen in the
 * permission matrix, which the **Permissions** button of the footer opens over this modal (Stage 6). The code never changes once the role exists;
 * a role the platform relies on cannot be changed at all, but the people who hold it can, by somebody who may change a person's access.
 */
@Component({
  selector: 'erp-role-form',
  imports: [ReactiveFormsModule, NgTemplateOutlet, Button, Checkbox, FormModal, FormSection, RolePeopleTab, Tab, TabContent, Tabs, TextInput, Textarea],
  templateUrl: './role-form.html',
})
export class RoleForm {
  private readonly api = inject(RolesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly recordModals = inject(RecordModals);
  protected readonly context = injectRecordModal<RoleDetail, RoleDetail>();

  protected readonly creating = this.context.mode === 'create';
  protected readonly viewPermissions = ADMINISTRATION_PERMISSIONS.rolePermissions.view;
  protected readonly successMessage = this.creating ? 'Role added.' : 'Role saved.';

  /** The platform's own roles are read-only for everybody. */
  protected readonly canEditDetails = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.role.edit) && this.context.record?.isSystem !== true);
  /** Who holds a role is a person's access, which has a permission of its own. */
  private readonly canEditPeople = computed(() => !this.creating && this.permissions.can(ADMINISTRATION_PERMISSIONS.userAccess.edit));
  /** The view offers Edit to a person who may change either half. */
  protected readonly canEdit = computed(() => this.canEditDetails() || this.canEditPeople());
  /** People are added and taken off from an edit, not from a view. */
  protected readonly peopleEditable = computed(() => this.context.mode === 'edit' && this.canEditPeople());

  /** The tab that is shown. */
  protected readonly tab = signal<string | null>('details');

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(50), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  /** The version of the role's row after the last thing that changed it: saving the permissions moves it too, so it is read again then. */
  private version = this.context.record?.version ?? 0;

  constructor() {
    const role = this.context.record;
    if (role !== null) {
      this.form.patchValue({ code: role.code, name: role.name, description: role.description ?? '', isActive: role.isActive });
      // The code is how the role is known to the platform: it is shown, and it does not change.
      this.form.controls.code.disable();
      // A person who may change who holds the role and not the role itself is shown the role as it is.
      if (this.context.mode === 'edit' && !this.canEditDetails()) {
        this.form.disable();
      }
    }
  }

  /** The Permissions button: the matrix of what the role grants, in a modal of its own over this one. */
  protected openPermissions(): void {
    const role = this.context.record;
    if (role === null) {
      return;
    }

    const mode = this.permissions.can(ADMINISTRATION_PERMISSIONS.rolePermissions.edit) && !role.isSystem ? 'edit' : 'view';
    void this.recordModals.open(rolePermissionsModal, { mode, id: role.id }).result.then((saved) => {
      if (saved !== undefined) {
        void this.readVersion(role.id);
      }
    });
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RoleDetail>> => {
    const role = this.context.record;
    if (role === null) {
      return saveRecord(this.api.create({ code: value.code.trim(), name: value.name.trim(), description: textOrNull(value.description) }), { 'role.code_taken': 'code' });
    }

    // Nothing of the role to save: the person came for its people, whom the tab has already dealt with.
    if (!this.canEditDetails() || !this.form.dirty) {
      return Promise.resolve({ ok: true, value: role });
    }
    return saveRecord(this.api.update(role.id, { name: value.name.trim(), description: textOrNull(value.description), version: this.version }));
  };

  /** Saving the permissions moved the role's version: what the next save of the details carries is what the server has now. */
  private async readVersion(id: number): Promise<void> {
    try {
      this.version = (await firstValueFrom(this.api.get(id))).version;
    } catch {
      // The next save says what is wrong with the version, and the person reloads.
    }
  }
}
