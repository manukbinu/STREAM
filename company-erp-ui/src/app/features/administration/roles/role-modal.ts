import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import type { RoleDetail } from './role-models';
import { RoleForm } from './role-form';
import { RolesApi } from './roles-api';

/** How a role opens: added, changed or looked at (docs/adr/0015). */
export const roleModal = defineRecordModal<RoleDetail, RoleDetail>({
  component: RoleForm,
  load: (id) => inject(RolesApi).get(id),
  header: (mode, role) => ({
    title: mode === 'create' ? 'Add role' : mode === 'edit' ? 'Edit role' : 'Role',
    recordLabel: role?.code,
    status: role === null ? undefined : role.isDeleted ? { label: 'Deleted', tone: 'neutral' } : role.isSystem ? { label: 'System role', tone: 'info' } : role.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
