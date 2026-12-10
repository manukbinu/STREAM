import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup } from '@angular/forms';
import { ApiError } from '@erp/core';
import { Alert, Button, FormModal, NotificationService, PERMISSION_CHECKER, PermissionIndex, PermissionTree, injectRecordModal, minimalGrants, sameGrants, type FormSaveResult, type PermissionGrant } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import type { RolePermissions } from '../permission-models';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { PermissionsApi } from '../permissions-api';
import type { RolePermissionsRecord, RolePermissionsSaved } from './role-permissions-modal';

/**
 * What a role grants, as the permission matrix, in the full-screen modal (docs/adr/0015). It is what every record form is: the modal knows when
 * it is dirty and busy, Save sends the grants and says what came of it, and Cancel asks first if there is something to lose.
 *
 *  - **Who may change it.** Only a person with `roles.permissions.edit`, and never a role the platform relies on, nor one that grants more than
 *    they hold (the server says so when it is read: `exceedsYours`); anybody else is shown the same matrix, flat, and told why. The server
 *    decides in the end: that nobody gives what they do not hold (`permissions.exceeds_yours`, with the codes it names) arrives as the words of
 *    the refusal above the matrix.
 *  - **What is sent** is the minimal list: no grant that a grant above already covers. A grant for a page that is not in the catalog (it was
 *    switched off) is neither shown nor sent: the server does not list those, and a save does not touch them.
 *  - **A stale version** (somebody saved the role since it was opened) is refused with 409; the person is offered the permissions as they
 *    are now, and the changes are made again, because merging two people's changes to what a role may do is not a thing to guess at.
 */
@Component({
  selector: 'erp-role-permissions-form',
  imports: [Alert, Button, FormModal, PermissionTree],
  templateUrl: './role-permissions-form.html',
  styleUrl: './role-permissions-form.scss',
})
export class RolePermissionsForm {
  private readonly api = inject(PermissionsApi);
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  protected readonly context = injectRecordModal<RolePermissionsRecord, RolePermissionsSaved>();

  private readonly record = this.context.record as RolePermissionsRecord;
  protected readonly role = this.record.role;
  protected readonly catalog = this.record.catalog;
  private readonly index = new PermissionIndex(this.catalog);

  protected readonly system = this.role.isSystem || this.record.permissions.system;
  /** The role grants more than the person holds: they may look at it, and an administrator gives only what they hold. */
  protected readonly exceedsYours = signal(false);
  /** The person may change what a role grants, and this role may be changed by them. */
  protected readonly mayEdit = computed(() => !this.system && !this.exceedsYours() && this.checker.can(ADMINISTRATION_PERMISSIONS.rolePermissions.edit));
  protected readonly readonly = computed(() => this.context.mode === 'view' || !this.mayEdit());
  protected readonly label = `Permissions of ${this.role.name}`;

  /** What the matrix holds: the minimal list. */
  protected readonly grants = signal<readonly PermissionGrant[]>([]);
  /** The role was saved by somebody else since it was opened. */
  protected readonly stale = signal(false);
  protected readonly reloading = signal(false);
  protected readonly reloadFailure = signal<string | null>(null);
  /** Only there to tell the modal whether there is something to lose: the matrix is not a form control. */
  protected readonly form = new FormGroup({ grants: new FormControl<readonly PermissionGrant[]>([], { nonNullable: true }) });

  /** What was read, as the matrix holds it, to tell whether anything changed. */
  private original: readonly PermissionGrant[] = [];
  /** The version of the role as it was read (or read again): what a save must carry. */
  private version = this.record.permissions.version;

  constructor() {
    this.adopt(this.record.permissions);
  }

  /** The person ticked or unticked a box: the matrix hands back the minimal list. */
  protected changed(next: readonly PermissionGrant[]): void {
    this.grants.set(next);
    const control = this.form.controls.grants;
    control.setValue(next);
    if (sameGrants(next, this.original)) {
      control.markAsPristine();
    } else {
      control.markAsDirty();
    }
  }

  protected readonly save = async (): Promise<FormSaveResult<RolePermissionsSaved>> => {
    const grants = minimalGrants(this.index, this.grants());
    const saved: RolePermissionsSaved = { roleId: this.role.id, grants };

    // Opened for editing by a person who may, on a role that turns out to grant more than they hold: there is nothing they can save.
    if (!this.mayEdit()) {
      return { ok: false, message: this.exceedsYours() ? 'This role grants more than you hold, so you cannot change it.' : 'You may not change what this role grants.' };
    }

    // Nothing to send: not a request for nothing, and not a version that moves for nothing. (The toast is said here, and not by the form modal,
    // because what it says depends on this: the modal reads its words when the save has answered, before the page has been drawn again.)
    if (sameGrants(grants, this.original)) {
      this.notifications.info('Nothing was changed.');
      return { ok: true, value: saved };
    }

    try {
      await firstValueFrom(this.api.saveRolePermissions(this.role.id, { version: this.version, grants }), { defaultValue: undefined });
      this.notifications.success('Permissions saved.');
      return { ok: true, value: saved };
    } catch (error) {
      return this.refused(ApiError.from(error), grants);
    }
  };

  /** Reads what the role grants now, and makes it what the matrix holds. What was changed here is lost, which the notice says. */
  protected async reload(): Promise<void> {
    this.reloading.set(true);
    this.reloadFailure.set(null);
    try {
      this.adopt(await firstValueFrom(this.api.rolePermissions(this.role.id)));
      this.stale.set(false);
    } catch (error) {
      this.reloadFailure.set(ApiError.from(error).message);
    } finally {
      this.reloading.set(false);
    }
  }

  // --- the rest -----------------------------------------------------------------------------------------------------------------

  /** Makes what the server says what the matrix holds, and what a change is measured against. */
  private adopt(permissions: RolePermissions): void {
    const known = minimalGrants(this.index, permissions.grants);
    this.version = permissions.version;
    this.original = known;
    this.exceedsYours.set(permissions.exceedsYours === true);
    this.grants.set(known);
    this.form.controls.grants.setValue(known);
    this.form.markAsPristine();
  }

  private refused(failure: ApiError, sent: readonly PermissionGrant[]): FormSaveResult<RolePermissionsSaved> {
    this.stale.set(failure.code === 'conflict.stale_record');
    if (this.stale()) {
      return { ok: false, message: 'Nothing was saved: somebody else saved this role while you had it open.' };
    }

    // A refused grant is named by its place in the list that was sent: "Create on Company" says more than `grants[3]`.
    const lines = Object.entries(failure.fieldErrors).map(([field, messages]) => {
      const at = /^grants\[(\d+)\]/i.exec(field)?.[1];
      const grant = at === undefined ? undefined : sent[Number(at)];
      const text = messages.join(' ');
      return grant === undefined ? text : `${this.actionName(grant.action)} on ${this.nodeName(grant.node)}: ${text}`;
    });
    return { ok: false, message: lines.length > 0 ? lines.join(' ') : failure.message };
  }

  private nodeName(code: string): string {
    return this.index.get(code)?.node.name ?? code;
  }

  private actionName(code: string): string {
    return code === 'all' ? 'All actions' : (this.index.columns.find((column) => column.code === code)?.name ?? code);
  }
}
