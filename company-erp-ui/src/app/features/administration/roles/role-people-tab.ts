import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ApiError } from '@erp/core';
import { Alert, Button, ConfirmService, DataCell, DataColumn, DataTable, FilterBar, Lookup, NotificationService, Paginator, RowActions, StatusBadge, type LookupSearch, type RowAction } from '@erp/ui';
import { firstValueFrom, map, tap } from 'rxjs';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import type { RolePerson } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import { UsersApi } from '../users/users-api';

// Not drawn as a danger button: a list of them would be a column of red, and the question that comes first is what keeps it safe.
const REMOVE: RowAction = { id: 'remove', label: 'Remove', icon: 'user-x', permission: ADMINISTRATION_PERMISSIONS.userAccess.edit };

/**
 * The people who hold a role, as a tab of the role (docs/adr/0015): a list that is searched and paged, a person added with a lookup over the
 * people the platform has, and a person taken off with a question first.
 *
 * **Each change is its own request.** Adding and removing are done at once, with a toast, and are not part of the Save of the form the tab is
 * in; the tab says so. When the server refuses (the last administrator cannot lose the System Administrator role; a person outside the
 * administrator's own companies is off limits; a role that grants more than the administrator holds cannot be given) its own words are shown
 * in an alert that stays until the next thing is done, since a toast would go before it could be read.
 *
 * It exists only once its tab has been shown (the tab creates its content then), so nothing is asked of the server until the person looks.
 */
@Component({
  selector: 'erp-role-people-tab',
  imports: [Alert, Button, DataCell, DataColumn, DataTable, FilterBar, Lookup, Paginator, RowActions, StatusBadge],
  templateUrl: './role-people-tab.html',
  styleUrl: './role-people-tab.scss',
})
export class RolePeopleTab {
  private readonly api = inject(PermissionsApi);
  private readonly users = inject(UsersApi);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);

  readonly roleId = input.required<number>();
  readonly roleName = input.required<string>();
  /** The person may add and take off people (`users.access.edit`) and the form is not just being looked at. */
  readonly editable = input(false);

  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(10);
  /** Counts up when what the list shows has changed under it (a person added or taken off): the list is read again. */
  private readonly changes = signal(0);

  /** The person chosen in the lookup, who is added by the button. */
  protected readonly chosen = signal<number | null>(null);
  protected readonly adding = signal(false);
  protected readonly removing = signal<number | null>(null);
  /** What the server said of the last thing that was refused. */
  protected readonly failure = signal<string | null>(null);

  private readonly resource = rxResource({
    params: () => ({ roleId: this.roleId(), page: this.page(), pageSize: this.pageSize(), search: this.search(), changes: this.changes() }),
    stream: ({ params }) => this.api.roleUsers(params.roleId, { page: params.page, pageSize: params.pageSize, search: params.search }),
  });

  protected readonly rows = computed<readonly RolePerson[]>(() => (this.resource.hasValue() ? this.resource.value().items : []));
  protected readonly total = computed(() => (this.resource.hasValue() ? this.resource.value().totalCount : 0));
  protected readonly loading = computed(() => this.resource.isLoading());
  protected readonly error = computed(() => {
    const error = this.resource.error();
    return error === undefined ? null : ApiError.from(error).message;
  });

  protected readonly rowKey = (person: RolePerson): number => person.id;
  protected readonly tone = (person: RolePerson) => (person.isActive ? null : ('muted' as const));
  protected readonly status = (person: RolePerson) => (person.isActive ? { tone: 'success' as const, label: 'Active' } : { tone: 'warning' as const, label: 'Inactive' });
  /** A person's one action, unless they cannot be changed or another is being done. */
  protected readonly actionsOf = (person: RolePerson): readonly RowAction[] =>
    this.editable() ? [{ ...REMOVE, disabled: this.removing() !== null && this.removing() !== person.id ? 'Another person is being taken off.' : false }] : [];

  /** The names of the people the lookup has found, to say whom the toast is about. */
  private readonly names = new Map<number, string>();

  /** What the lookup asks: active people whose name or username has what was typed. */
  protected readonly find: LookupSearch<number> = (term) =>
    this.users.list({ page: 1, pageSize: 10, search: term, status: 'active', sortBy: 'displayName', sortDirection: 'asc' }).pipe(
      map((result) => result.items.map((user) => ({ value: user.id, label: user.displayName, description: user.username }))),
      tap((options) => options.forEach((option) => this.names.set(option.value, option.label))),
    );

  constructor() {
    // A page that is not there any more (the last person on the last page was taken off) is the last one that is.
    effect(() => {
      const value = this.resource.hasValue() ? this.resource.value() : null;
      if (value !== null && value.totalPages > 0 && this.page() > value.totalPages) {
        untracked(() => this.page.set(value.totalPages));
      }
    });
  }

  protected setSearch(text: string): void {
    this.search.set(text);
    this.page.set(1);
  }

  protected setPageSize(size: number): void {
    this.pageSize.set(size);
    this.page.set(1);
  }

  protected reload(): void {
    this.resource.reload();
  }

  protected act(id: string, person: RolePerson): void {
    if (id === 'remove') {
      void this.remove(person);
    }
  }

  /**
   * Enter in the lookup. While its list is open it chooses a person, which the lookup does itself (and says so by cancelling the key). With the
   * list shut it is the form's: a form modal saves on Enter in a single-line field, and a browser submits a form on it, which would save the role
   * and close it. So the key goes no further here: it adds the person that was chosen, and otherwise does nothing.
   */
  protected enterInLookup(event: Event): void {
    const chosenByTheList = event.defaultPrevented;
    event.preventDefault();
    event.stopPropagation();
    if (!chosenByTheList && this.chosen() !== null) {
      void this.add();
    }
  }

  protected async add(): Promise<void> {
    const userId = this.chosen();
    if (userId === null || this.adding()) {
      return;
    }

    this.adding.set(true);
    this.failure.set(null);
    try {
      await firstValueFrom(this.api.addRoleUser(this.roleId(), userId), { defaultValue: undefined });
      this.notifications.success(`${this.names.get(userId) ?? 'The person'} now holds ${this.roleName()}.`);
      this.chosen.set(null);
      this.changes.update((count) => count + 1);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    } finally {
      this.adding.set(false);
    }
  }

  private async remove(person: RolePerson): Promise<void> {
    const sure = await this.confirm.ask({
      title: `Remove ${person.displayName} from ${this.roleName()}?`,
      message: `${person.displayName} loses what this role gives them. They keep what their other roles give them.`,
      confirmLabel: 'Remove',
      cancelLabel: 'Cancel',
      tone: 'danger',
    });
    if (!sure) {
      return;
    }

    this.removing.set(person.id);
    this.failure.set(null);
    try {
      await firstValueFrom(this.api.removeRoleUser(this.roleId(), person.id), { defaultValue: undefined });
      this.notifications.success(`${person.displayName} no longer holds ${this.roleName()}.`);
      this.changes.update((count) => count + 1);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    } finally {
      this.removing.set(null);
    }
  }
}
