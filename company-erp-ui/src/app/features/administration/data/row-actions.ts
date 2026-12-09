import type { RowAction } from '@erp/ui';

/** The permissions that decide what a row offers (`ADMINISTRATION_PERMISSIONS.company`, and so on). */
export interface RowPermissions {
  readonly edit: string;
  readonly delete: string;
  readonly restore: string;
}

export interface RowActionOptions {
  /** A record that cannot be changed (a role the platform relies on): it offers View and nothing else. */
  readonly readOnly?: boolean;
  /** Why a record cannot be changed right now ("A closed year cannot be changed"), shown as the reason Edit is off. */
  readonly editBlocked?: string;
  /** Why a record cannot be deleted right now ("It has people assigned"), shown as the reason the action is off. */
  readonly deleteBlocked?: string;
  /** Why a record cannot be switched off right now ("It is you"). */
  readonly deactivateBlocked?: string;
  /** Extra actions of the screen, put after View and Edit and before switching on or off (Reset password, Access, ...). */
  readonly extra?: readonly RowAction[];
}

/**
 * What a row of an Administration list offers: View, Edit, switch on or off, Delete; a record that is deleted offers View and Restore.
 * The order is the one the row shows them in: the first two are buttons, the rest are in the menu, and the destructive one is last.
 * Permissions hide what the person may not do (the server refuses it anyway).
 *
 * It returns the same array for the same row while the list is not loaded again, which is what `erp-row-actions` wants.
 */
export function rowActionsFor(permissions: RowPermissions): <T extends { readonly isActive: boolean; readonly isDeleted: boolean }>(row: T, options?: RowActionOptions) => readonly RowAction[] {
  const memo = new WeakMap<object, readonly RowAction[]>();

  return (row, options = {}) => {
    const cached = memo.get(row);
    if (cached !== undefined) {
      return cached;
    }

    const view: RowAction = { id: 'view', label: 'View', icon: 'eye' };
    let actions: readonly RowAction[];

    if (row.isDeleted) {
      actions = [view, { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: permissions.restore }];
    } else if (options.readOnly === true) {
      actions = [view];
    } else {
      actions = [
        view,
        { id: 'edit', label: 'Edit', icon: 'pencil', permission: permissions.edit, disabled: options.editBlocked ?? false },
        ...(options.extra ?? []),
        row.isActive
          ? { id: 'deactivate', label: 'Deactivate', icon: 'ban', permission: permissions.edit, disabled: options.deactivateBlocked ?? false }
          : { id: 'activate', label: 'Activate', icon: 'circle-check', permission: permissions.edit },
        { id: 'delete', label: 'Delete', icon: 'trash-2', permission: permissions.delete, tone: 'danger', disabled: options.deleteBlocked ?? false },
      ];
    }

    memo.set(row, actions);
    return actions;
  };
}
