import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { forkJoin } from 'rxjs';
import type { PermissionCatalog, PermissionGrant, RolePermissions } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import type { RoleDetail } from './role-models';
import { RolePermissionsForm } from './role-permissions-form';
import { RolesApi } from './roles-api';

/** What the permission matrix of a role opens with: the role, what it grants (with the version it was read at) and the catalog of what can be granted. */
export interface RolePermissionsRecord {
  readonly role: RoleDetail;
  readonly permissions: RolePermissions;
  readonly catalog: PermissionCatalog;
}

/** What it closes with when the permissions were saved. */
export interface RolePermissionsSaved {
  readonly roleId: number;
  readonly grants: readonly PermissionGrant[];
}

/**
 * How the permissions of a role open: the matrix, in a full-screen modal (docs/adr/0015: a record too big for a window is still not a page).
 * The three things it needs are read first and together, so the matrix is there at its first render; a role that cannot be read is a toast and
 * no modal.
 */
export const rolePermissionsModal = defineRecordModal<RolePermissionsRecord, RolePermissionsSaved>({
  component: RolePermissionsForm,
  load: (id) => {
    const permissions = inject(PermissionsApi);
    return forkJoin({ role: inject(RolesApi).get(id), permissions: permissions.rolePermissions(id), catalog: permissions.catalog() });
  },
  header: (mode, record) => ({
    // Opened for editing by a person who may, on a role that turns out to grant more than they hold: they are only looking, and the title says so.
    title: mode === 'edit' && record !== null && !record.permissions.exceedsYours && !record.permissions.system ? 'Edit role permissions' : 'Role permissions',
    description: 'What people who hold the role may do. A grant on a row covers everything under it, pages added to the catalog later included.',
    recordLabel: record?.role.name,
    status: record === null ? undefined : record.role.isSystem || record.permissions.system ? { label: 'System role', tone: 'info' } : undefined,
  }),
  size: 'fullscreen',
});
