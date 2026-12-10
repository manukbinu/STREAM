import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import type { PagedResult } from '../data/paged-result';
import type { RolePerson } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import type { UserSummary } from '../users/user-models';
import { UsersApi } from '../users/users-api';
import { RolePeopleTab } from './role-people-tab';

const person = (id: number, displayName: string, username: string, isActive = true): RolePerson => ({ id, displayName, username, isActive });
const page = (items: RolePerson[], overrides: Partial<PagedResult<RolePerson>> = {}): PagedResult<RolePerson> => ({
  items,
  page: 1,
  pageSize: 10,
  totalCount: items.length,
  totalPages: items.length > 0 ? 1 : 0,
  hasPrevious: false,
  hasNext: false,
  ...overrides,
});

const ADA = person(1, 'Ada Lovelace', 'ada');
const ALAN = person(2, 'Alan Turing', 'alan', false);

const user = (id: number, displayName: string, username: string): UserSummary => ({
  id,
  displayName,
  username,
  email: null,
  isActive: true,
  isDeleted: false,
  isLockedOut: false,
  mustChangePassword: false,
  lastLoginAt: null,
  roles: [],
  version: id,
});

@Component({
  imports: [RolePeopleTab],
  template: `<erp-role-people-tab [roleId]="7" roleName="Accountant" [editable]="editable()" />`,
})
class Host {
  readonly editable = signal(true);
}

describe('RolePeopleTab', () => {
  const roleUsers = vi.fn();
  const addRoleUser = vi.fn();
  const removeRoleUser = vi.fn();
  const listUsers = vi.fn();
  const ask = vi.fn();

  beforeEach(() => {
    [roleUsers, addRoleUser, removeRoleUser, listUsers, ask].forEach((call) => call.mockReset());
    roleUsers.mockReturnValue(of(page([ADA, ALAN])));
    ask.mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: PermissionsApi, useValue: { roleUsers, addRoleUser, removeRoleUser } },
        { provide: UsersApi, useValue: { list: listUsers } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render(editable = true) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.editable.set(editable);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const rows = () => [...element.querySelectorAll('tbody tr')].map((row) => textOf(row as HTMLElement));
    const button = (name: string) => [...element.querySelectorAll('button')].find((candidate) => (candidate.getAttribute('aria-label') ?? candidate.textContent?.trim()) === name) as HTMLButtonElement;
    const press = async (target: HTMLElement) => {
      target.click();
      fixture.detectChanges();
      await settle();
    };
    const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
    return { fixture, host: fixture.componentInstance, element, rows, button, press, toasts };
  }

  describe('the list', () => {
    it('shows who holds the role, their usernames and whether they are active, and asks for the first page of ten', async () => {
      const { rows } = await render();

      expect(roleUsers).toHaveBeenCalledExactlyOnceWith(7, { page: 1, pageSize: 10, search: '' });
      expect(rows()).toEqual([expect.stringContaining('Ada Lovelace'), expect.stringContaining('Alan Turing')]);
      expect(rows()[0]).toContain('ada');
      expect(rows()[0]).toContain('Active');
      expect(rows()[1]).toContain('Inactive');
    });

    it('goes to another page, and says how many there are', async () => {
      roleUsers.mockReturnValue(of(page([ADA], { totalCount: 25, totalPages: 3, hasNext: true })));
      const { element, button, press } = await render();
      expect(textOf(element)).toContain('1–10 of 25');

      await press(button('Next page'));

      expect(roleUsers).toHaveBeenLastCalledWith(7, { page: 2, pageSize: 10, search: '' });
    });

    it('searches from the first page again, with what was typed', async () => {
      roleUsers.mockReturnValue(of(page([ADA], { totalCount: 25, totalPages: 3, hasNext: true })));
      const { element, button, press, fixture } = await render();
      await press(button('Next page'));

      const field = element.querySelector('input[type="search"]') as HTMLInputElement;
      field.value = 'ada';
      field.dispatchEvent(new Event('input', { bubbles: true }));
      field.dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      await settle();

      expect(roleUsers).toHaveBeenLastCalledWith(7, { page: 1, pageSize: 10, search: 'ada' });
    });

    it('goes back to the last page that is there when the page it was on has gone', async () => {
      roleUsers.mockReturnValueOnce(of(page([ADA], { totalCount: 25, totalPages: 3, hasNext: true })));
      const { button, press } = await render();
      // The second page is no longer there: the people on it were taken off by somebody else.
      roleUsers.mockReturnValueOnce(of(page([], { page: 2, totalCount: 10, totalPages: 1 })));
      roleUsers.mockReturnValue(of(page([ADA])));

      await press(button('Next page'));

      await vi.waitFor(() => expect(roleUsers).toHaveBeenLastCalledWith(7, { page: 1, pageSize: 10, search: '' }));
    });

    it('says nobody holds the role, and that nobody matches a search', async () => {
      roleUsers.mockReturnValue(of(page([])));
      const { element, fixture } = await render();
      expect(textOf(element)).toContain('Nobody holds this role yet');
      expect(textOf(element)).toContain('Add a person above.');

      const field = element.querySelector('input[type="search"]') as HTMLInputElement;
      field.value = 'zzz';
      field.dispatchEvent(new Event('input', { bubbles: true }));
      field.dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      await settle();

      expect(textOf(element)).toContain('Nobody matches');
    });

    it('says why it could not be read, and reads again with Retry', async () => {
      roleUsers.mockReturnValueOnce(throwError(() => new ApiError(0, 'network_error', 'The server cannot be reached. Check your connection and try again.')));
      const { element, button, press, rows } = await render();
      expect(textOf(element)).toContain('The server cannot be reached.');

      await press(button('Retry'));

      expect(rows()[0]).toContain('Ada Lovelace');
      expect(roleUsers).toHaveBeenCalledTimes(2);
    });

    it('is only read, with no way to add or take off, when the tab is not editable', async () => {
      const { element, button } = await render(false);

      expect(textOf(element)).not.toContain('Add a person');
      expect(button('Remove, Ada Lovelace')).toBeUndefined();
      expect(textOf(element)).toContain('Everybody who holds this role.');
    });
  });

  describe('taking a person off', () => {
    it('asks first, does it at once, says so in a toast and reads the list again', async () => {
      removeRoleUser.mockReturnValue(of(null));
      const { button, press, toasts } = await render();

      await press(button('Remove, Ada Lovelace'));

      expect(ask).toHaveBeenCalledOnce();
      expect(ask.mock.calls[0][0]).toMatchObject({ title: 'Remove Ada Lovelace from Accountant?', confirmLabel: 'Remove', tone: 'danger' });
      await vi.waitFor(() => expect(removeRoleUser).toHaveBeenCalledExactlyOnceWith(7, 1));
      await vi.waitFor(() => expect(toasts()).toEqual(['Ada Lovelace no longer holds Accountant.']));
      await vi.waitFor(() => expect(roleUsers).toHaveBeenCalledTimes(2));
    });

    it('does nothing when the answer is no', async () => {
      ask.mockResolvedValue(false);
      const { button, press, toasts } = await render();

      await press(button('Remove, Ada Lovelace'));

      expect(removeRoleUser).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
      expect(roleUsers).toHaveBeenCalledTimes(1);
    });

    it('shows the words of the server when it refuses, in an alert that can be put away, and keeps the list', async () => {
      removeRoleUser.mockReturnValue(throwError(() => new ApiError(409, 'user.last_administrator', 'Ada Lovelace is the last administrator. Give the role to somebody else first.')));
      const { element, button, press, toasts, rows } = await render();

      await press(button('Remove, Ada Lovelace'));

      await vi.waitFor(() => expect(textOf(element)).toContain('Ada Lovelace is the last administrator. Give the role to somebody else first.'));
      expect(toasts()).toEqual([]);
      expect(rows()).toHaveLength(2);
      expect(roleUsers).toHaveBeenCalledTimes(1);

      await press(button('Dismiss'));
      expect(textOf(element)).not.toContain('is the last administrator');
    });
  });

  describe('adding a person', () => {
    const field = (element: HTMLElement) => element.querySelector('erp-lookup input.native') as HTMLInputElement;
    const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

    /** Types into the lookup, waits out the pause after typing, and chooses the first person it found. */
    async function choose(element: HTMLElement, text: string) {
      vi.useFakeTimers();
      field(element).value = text;
      field(element).dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      await vi.advanceTimersByTimeAsync(300);
      await settle();
      options()[0].click();
      await settle();
      vi.useRealTimers();
    }

    it('asks for active people whose name has what was typed, and offers them by name and username', async () => {
      listUsers.mockReturnValue(of({ items: [user(9, 'Grace Hopper', 'grace'), user(10, 'Grace Kelly', 'gkelly')], page: 1, pageSize: 10, totalCount: 2, totalPages: 1, hasPrevious: false, hasNext: false }));
      const { element } = await render();
      vi.useFakeTimers();
      field(element).value = 'gra';
      field(element).dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      await vi.advanceTimersByTimeAsync(300);
      await settle();

      expect(listUsers).toHaveBeenCalledWith({ page: 1, pageSize: 10, search: 'gra', status: 'active', sortBy: 'displayName', sortDirection: 'asc' });
      expect(options()).toHaveLength(2);
      expect(options()[0].textContent).toContain('Grace Hopper');
      expect(options()[0].textContent).toContain('grace');
      expect(options()[1].textContent).toContain('Grace Kelly');
      expect(options()[1].textContent).toContain('gkelly');
    });

    it('cannot be pressed until somebody is chosen', async () => {
      const { button } = await render();

      expect(button('Add person').getAttribute('disabled')).not.toBeNull();
    });

    it('gives the role to the person that was chosen, says so, reads the list again and empties the lookup', async () => {
      listUsers.mockReturnValue(of({ items: [user(9, 'Grace Hopper', 'grace')], page: 1, pageSize: 10, totalCount: 1, totalPages: 1, hasPrevious: false, hasNext: false }));
      addRoleUser.mockReturnValue(of(null));
      const { element, button, press, toasts } = await render();
      await choose(element, 'gra');
      expect(field(element).value).toBe('Grace Hopper');

      await press(button('Add person'));

      await vi.waitFor(() => expect(addRoleUser).toHaveBeenCalledExactlyOnceWith(7, 9));
      await vi.waitFor(() => expect(toasts()).toEqual(['Grace Hopper now holds Accountant.']));
      await vi.waitFor(() => expect(roleUsers).toHaveBeenCalledTimes(2));
      await vi.waitFor(() => expect(field(element).value).toBe(''));
      expect(button('Add person').getAttribute('disabled')).not.toBeNull();
    });

    it('shows the words of the server when a role cannot be given, and keeps the person chosen', async () => {
      listUsers.mockReturnValue(of({ items: [user(9, 'Grace Hopper', 'grace')], page: 1, pageSize: 10, totalCount: 1, totalPages: 1, hasPrevious: false, hasNext: false }));
      addRoleUser.mockReturnValue(throwError(() => new ApiError(403, 'access.role_exceeds_your_permissions', 'You cannot give a role that grants more than you hold.')));
      const { element, button, press, toasts } = await render();
      await choose(element, 'gra');

      await press(button('Add person'));

      await vi.waitFor(() => expect(textOf(element)).toContain('You cannot give a role that grants more than you hold.'));
      expect(toasts()).toEqual([]);
      expect(field(element).value).toBe('Grace Hopper');
      expect(roleUsers).toHaveBeenCalledTimes(1);
    });
  });

  describe('the Enter key, which a form modal takes for Save in a single-line field', () => {
    const enter = () => new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });

    it('is kept in the search box for the search', async () => {
      const { element } = await render();
      const heard = vi.fn();
      element.addEventListener('keydown', heard);

      const key = enter();
      (element.querySelector('input[type="search"]') as HTMLInputElement).dispatchEvent(key);

      expect(heard).not.toHaveBeenCalled();
      // Cancelled too: a browser submits the form round a text field on Enter, and that would save the role.
      expect(key.defaultPrevented).toBe(true);
    });

    it('is kept in the lookup, and adds the person that was chosen when its list is shut', async () => {
      listUsers.mockReturnValue(of({ items: [user(9, 'Grace Hopper', 'grace')], page: 1, pageSize: 10, totalCount: 1, totalPages: 1, hasPrevious: false, hasNext: false }));
      addRoleUser.mockReturnValue(of(null));
      const { element } = await render();
      const heard = vi.fn();
      element.addEventListener('keydown', heard);
      const field = () => element.querySelector('erp-lookup input.native') as HTMLInputElement;

      // Nothing is chosen: Enter does nothing, nothing round the tab hears it, and it is cancelled so that the browser does not submit the form.
      const idle = enter();
      field().dispatchEvent(idle);
      await settle();
      expect(addRoleUser).not.toHaveBeenCalled();
      expect(heard).not.toHaveBeenCalled();
      expect(idle.defaultPrevented).toBe(true);

      // With the list open Enter chooses the person (the lookup's own), and does not add them: that is the button's.
      vi.useFakeTimers();
      field().value = 'gra';
      field().dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      await vi.advanceTimersByTimeAsync(300);
      await settle();
      field().dispatchEvent(enter());
      await settle();
      vi.useRealTimers();
      expect(field().value).toBe('Grace Hopper');
      expect(addRoleUser).not.toHaveBeenCalled();
      expect(heard).not.toHaveBeenCalled();

      // With the list shut, and somebody chosen, Enter adds them.
      field().dispatchEvent(enter());
      await vi.waitFor(() => expect(addRoleUser).toHaveBeenCalledExactlyOnceWith(7, 9));
      expect(heard).not.toHaveBeenCalled();
    });
  });

  it('has nothing an accessibility check can fault, editing and reading', async () => {
    const { element, host, fixture } = await render();
    await expectNoAxeViolations(element);

    host.editable.set(false);
    fixture.detectChanges();
    await settle();
    await expectNoAxeViolations(element);
  });
});
