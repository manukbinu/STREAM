import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AuthService } from '@erp/core';
import {
  AddButton,
  DataCell,
  DataColumn,
  DataTable,
  FilterBar,
  ListPage,
  ModalService,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  StatusBadge,
  injectListQuery,
  injectRecordRouting,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { catchError, map, of } from 'rxjs';
import { injectEmptyText } from '../data/empty-text';
import { injectRecordList, type RowCommand } from '../data/record-list';
import { rowActionsFor } from '../data/row-actions';
import { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus } from '../data/status';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { RolesApi } from '../roles/roles-api';
import { UserPasswordDialog, type UserPasswordData } from './user-password-dialog';
import { userModal } from './user-modal';
import type { UserSummary } from './user-models';
import { UsersApi } from './users-api';

const RESET_PASSWORD: RowAction = { id: 'reset-password', label: 'Reset password', icon: 'key-round', permission: ADMINISTRATION_PERMISSIONS.user.edit };
const ACCESS: RowAction = { id: 'access', label: 'Roles and access', icon: 'shield-check', permission: ADMINISTRATION_PERMISSIONS.userAccess.view };

/**
 * Users: the people who can sign in, their state, their roles, and what an administrator does for them: change them, switch them on and off,
 * reset a password, give roles and companies. A person cannot switch themselves off or delete themselves, and the list says why instead of
 * hiding the action.
 */
@Component({
  selector: 'erp-user-list',
  imports: [AddButton, DataCell, DataColumn, DataTable, DatePipe, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select, StatusBadge],
  templateUrl: './user-list.html',
})
export class UserList {
  private readonly modals = inject(ModalService);
  private readonly me = inject(AuthService);
  protected readonly permissions = ADMINISTRATION_PERMISSIONS.user;
  protected readonly emptyText = injectEmptyText(this.permissions.create);

  protected readonly query = injectListQuery({
    defaultSort: { by: 'displayName', direction: 'asc' },
    sortKeys: ['username', 'displayName', 'email', 'lastLoginAt', 'isActive', 'createdAt'],
    filters: { status: { default: 'all', values: STATUS_FILTER_VALUES }, roleId: { numeric: true } },
  });
  protected readonly list = injectRecordList<UserSummary>({ api: inject(UsersApi), query: this.query, noun: 'person', nameOf: (user) => user.displayName });
  protected readonly records = injectRecordRouting(userModal, { onSaved: () => this.list.reload(), parameters: ['tab'] });

  /** The roles to filter by. A person who may see users but not roles simply has no such filter. */
  private readonly rolesApi = inject(RolesApi);
  private readonly roles = rxResource({
    stream: () =>
      this.rolesApi
        .list({ page: 1, pageSize: 200, sortBy: 'name', sortDirection: 'asc' })
        .pipe(
          map((page) => page.items.map((role) => ({ value: String(role.id), label: role.name }))),
          catchError(() => of([] as SelectOption<string>[])),
        ),
  });

  protected readonly statusOptions: readonly SelectOption<string>[] = STATUS_FILTER_OPTIONS;
  protected readonly roleOptions = computed<readonly SelectOption<string>[]>(() => [{ value: '', label: 'Any role' }, ...(this.roles.hasValue() ? this.roles.value() : [])]);
  protected readonly status = recordStatus;
  protected readonly rowKey = (user: UserSummary): number => user.id;
  protected readonly tone = (user: UserSummary) => (user.isDeleted ? ('removed' as const) : user.isActive ? null : ('muted' as const));
  protected readonly roleNames = (user: UserSummary): string => user.roles.map((role) => role.name).join(', ');
  private readonly actions = rowActionsFor(this.permissions);

  protected actionsOf(user: UserSummary) {
    const you = user.id === this.me.user()?.id;
    return this.actions(user, {
      extra: [RESET_PASSWORD, ACCESS],
      deactivateBlocked: you ? 'You cannot switch off your own account.' : undefined,
      deleteBlocked: you ? 'You cannot delete your own account.' : undefined,
    });
  }

  protected act(id: string, user: UserSummary): void {
    switch (id) {
      case 'view':
        this.records.view(user.id);
        break;
      case 'edit':
        this.records.edit(user.id);
        break;
      case 'access':
        this.records.edit(user.id, { tab: 'access' });
        break;
      case 'reset-password':
        this.modals.open<UserPasswordDialog, unknown, UserPasswordData>(UserPasswordDialog, {
          title: 'Reset password',
          recordLabel: user.username,
          mode: 'edit',
          size: 'sm',
          data: { id: user.id, name: user.displayName },
        });
        break;
      default:
        void this.list.run(id as RowCommand, user);
    }
  }
}
