import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Checkbox, FormModal, FormSection, PERMISSION_CHECKER, TextInput, Textarea, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { saveRecord, textOrNull } from '../data/save-result';
import { requiredText, trimmed } from '../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import type { RoleDetail } from './role-models';
import { RolesApi } from './roles-api';

/** Lower-case letters, digits and hyphens: what the server accepts for a role's code. */
const CODE_PATTERN = /^[a-z0-9-]+$/;

/**
 * A role: a name that people are given, and what it is for. What a role allows is chosen in the permission matrix (Stage 6), so this form has
 * none of that. The code never changes once the role exists; a role the platform relies on cannot be changed at all.
 */
@Component({
  selector: 'erp-role-form',
  imports: [ReactiveFormsModule, Checkbox, FormModal, FormSection, TextInput, Textarea],
  templateUrl: './role-form.html',
})
export class RoleForm {
  private readonly api = inject(RolesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<RoleDetail, RoleDetail>();

  protected readonly creating = this.context.mode === 'create';
  /** The platform's own roles are read-only for everybody. */
  protected readonly canEdit = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.role.edit) && this.context.record?.isSystem !== true);
  protected readonly successMessage = this.creating ? 'Role added.' : 'Role saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(50), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const role = this.context.record;
    if (role !== null) {
      this.form.patchValue({ code: role.code, name: role.name, description: role.description ?? '', isActive: role.isActive });
      // The code is how the role is known to the platform: it is shown, and it does not change.
      this.form.controls.code.disable();
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RoleDetail>> => {
    const role = this.context.record;
    const call =
      role === null
        ? this.api.create({ code: value.code.trim(), name: value.name.trim(), description: textOrNull(value.description) })
        : this.api.update(role.id, { name: value.name.trim(), description: textOrNull(value.description), version: role.version });

    return saveRecord(call, { 'role.code_taken': 'code' });
  };
}
