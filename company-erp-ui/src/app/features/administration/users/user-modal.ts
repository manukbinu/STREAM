import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { UserForm } from './user-form';
import type { UserDetail } from './user-models';
import { UsersApi } from './users-api';

/** How a person opens: added, changed or looked at (docs/adr/0015), with two tabs once they exist. */
export const userModal = defineRecordModal<UserDetail, UserDetail>({
  component: UserForm,
  load: (id) => inject(UsersApi).get(id),
  header: (mode, user) => ({
    title: mode === 'create' ? 'Add user' : mode === 'edit' ? 'Edit user' : (user?.displayName ?? 'User'),
    recordLabel: user?.username,
    status:
      user === null
        ? undefined
        : user.isDeleted
          ? { label: 'Deleted', tone: 'neutral' }
          : user.isLockedOut
            ? { label: 'Locked', tone: 'danger' }
            : user.isActive
              ? undefined
              : { label: 'Inactive', tone: 'warning' },
  }),
  // Two tabs, the second of them tall: one size for both, so that switching does not make the modal jump.
  size: 'lg',
  saveAndNew: true,
});
