import { Component, inject } from '@angular/core';
import { AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, PERMISSION_CHECKER, Paginator, RecordLink, RecordModals, RowActions, Select, StatusBadge, injectListQuery, injectRecordRouting, type RowAction, type SelectOption } from '@erp/ui';
import { injectEmptyText } from '../data/empty-text';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { roleModal } from './role-modal';
import type { RoleSummary } from './role-models';
import { rolePermissionsModal } from './role-permissions-modal';
import { RolesApi } from './roles-api';

/** What a role grants, in the permission matrix: a person who may look at it sees this action, and the server decides what they may do there. */
const PERMISSIONS: RowAction = { id: 'permissions', label: 'Permissions', icon: 'shield-check', permission: ADMINISTRATION_PERMISSIONS.rolePermissions.view };

/**
 * Roles: the named bundles of permission that people are given. A role the platform relies on can be looked at, and so can what it grants; a
 * role that people hold cannot be deleted until they are given another. What a role allows is chosen in the permission matrix, which the
 * Permissions action of a row opens in a full-screen modal (Stage 6).
 */
@Component({
  selector: 'erp-role-list',
  imports: [AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './role-list.html',
})
export class RoleList {
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly recordModals = inject(RecordModals);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.role;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'isActive', 'userCount', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<RoleSummary>({ api: inject(RolesApi), query: this.query, noun: 'role', nameOf: (role) => role.name });
  // The list is read again whenever the role's modal closes, not only when the role was saved: the people of a role are added and taken off
  // in it at once, apart from Save, and the list says how many there are. And after Save and New, so the new role shows while the modal is open.
  protected readonly records = injectRecordRouting(roleModal, { onSaved: () => this.list.reload(), onClosed: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (role: RoleSummary): number => role.id;
  protected readonly tone = (role: RoleSummary) => (role.isDeleted ? ('removed' as const) : role.isActive ? null : ('muted' as const));
  private readonly actions = rowActionsFor(this.permissions);
  /** What each row offers, kept so that a row is given the same array until the list is read again. */
  private readonly offered = new WeakMap<RoleSummary, readonly RowAction[]>();

  protected actionsOf(role: RoleSummary): readonly RowAction[] {
    let offered = this.offered.get(role);
    if (offered === undefined) {
      const base = this.actions(role, {
        readOnly: role.isSystem,
        deleteBlocked: role.userCount > 0 ? 'People hold this role. Give them another first.' : undefined,
        extra: [PERMISSIONS],
      });
      // A role the platform relies on offers nothing that changes it, but what it grants can be looked at.
      offered = role.isSystem && !role.isDeleted ? [...base, PERMISSIONS] : base;
      this.offered.set(role, offered);
    }
    return offered;
  }

  protected act(id: string, role: RoleSummary): void {
    switch (id) {
      case 'view':
        this.records.view(role.id);
        break;
      case 'edit':
        this.records.edit(role.id);
        break;
      case 'permissions':
        // Changed by a person who may, and never for a role the platform relies on; the others look. The server decides in the end.
        void this.recordModals.open(rolePermissionsModal, { mode: this.checker.can(ADMINISTRATION_PERMISSIONS.rolePermissions.edit) && !role.isSystem ? 'edit' : 'view', id: role.id }).result;
        break;
      default:
        void this.list.run(id as RowCommand, role);
    }
  }
}
