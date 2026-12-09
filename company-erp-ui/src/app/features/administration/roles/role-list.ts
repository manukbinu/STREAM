import { Component, inject } from '@angular/core';
import { AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge, injectListQuery, injectRecordRouting, type SelectOption } from '@erp/ui';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { roleModal } from './role-modal';
import type { RoleSummary } from './role-models';
import { RolesApi } from './roles-api';

/**
 * Roles: the named bundles of permission that people are given. A role the platform relies on can be looked at and nothing else; a role that
 * people hold cannot be deleted until they are given another. What a role allows is chosen in the permission matrix (Stage 6).
 */
@Component({
  selector: 'erp-role-list',
  imports: [AddButton, DataCell, DataColumn, DataTable, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './role-list.html',
})
export class RoleList {
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.role;

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'isActive', 'userCount', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES } },
  });
  protected readonly list = injectRecordList<RoleSummary>({ api: inject(RolesApi), query: this.query, noun: 'role', nameOf: (role) => role.name });
  protected readonly records = injectRecordRouting(roleModal, { onSaved: () => this.list.reload() });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly status = recordStatus;
  protected readonly rowKey = (role: RoleSummary): number => role.id;
  protected readonly tone = (role: RoleSummary) => (role.isDeleted ? ('removed' as const) : role.isActive ? null : ('muted' as const));
  private readonly actions = rowActionsFor(this.permissions);

  protected actionsOf(role: RoleSummary) {
    return this.actions(role, {
      readOnly: role.isSystem,
      deleteBlocked: role.userCount > 0 ? 'People hold this role. Give them another first.' : undefined,
    });
  }

  protected act(id: string, role: RoleSummary): void {
    switch (id) {
      case 'view':
        this.records.view(role.id);
        break;
      case 'edit':
        this.records.edit(role.id);
        break;
      default:
        void this.list.run(id as RowCommand, role);
    }
  }
}
