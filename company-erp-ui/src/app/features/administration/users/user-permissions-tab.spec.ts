import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { COMPANY, ROLE, permissionCatalog } from '../../../../testing/permissions';
import type { UserPermissionRule } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import { UserEffectiveView } from './user-effective-view';
import { UserPermissionsTab } from './user-permissions-tab';

const USERS_MENU = 'administration.basic.users';

const RULES: readonly UserPermissionRule[] = [
  { id: 1, node: COMPANY, action: 'edit', effect: 'grant', reason: 'Month-end close' },
  { id: 2, node: USERS_MENU, action: 'delete', effect: 'deny', reason: 'Left the company' },
];

@Component({
  imports: [UserPermissionsTab],
  template: `<erp-user-permissions-tab [userId]="41" userName="Ada Lovelace" [editable]="editable()" />`,
})
class Host {
  readonly editable = signal(true);
}

describe('UserPermissionsTab', () => {
  const catalog = vi.fn();
  const userPermissions = vi.fn();
  const setUserRule = vi.fn();
  const removeUserRule = vi.fn();
  const ask = vi.fn();
  const openModal = vi.fn();

  beforeEach(() => {
    [catalog, userPermissions, setUserRule, removeUserRule, ask, openModal].forEach((call) => call.mockReset());
    catalog.mockReturnValue(of(permissionCatalog()));
    userPermissions.mockReturnValue(of({ version: 3, rules: RULES }));
    ask.mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: PermissionsApi, useValue: { catalog, userPermissions, setUserRule, removeUserRule } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: ModalService, useValue: { open: openModal } },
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

    /** Opens the select that has this label, and says what it offers. */
    const select = (label: string) => [...element.querySelectorAll<HTMLButtonElement>('erp-select button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith(label)) as HTMLButtonElement;
    const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
    const optionLabels = () => options().map((option) => option.querySelector('.option-label')?.textContent?.trim());
    const choose = async (label: string, option: string) => {
      select(label).click();
      fixture.detectChanges();
      await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
      (options().find((candidate) => candidate.querySelector('.option-label')?.textContent?.trim() === option) as HTMLElement).click();
      fixture.detectChanges();
      await settle();
    };
    return { fixture, host: fixture.componentInstance, element, rows, button, press, toasts, select, options, optionLabels, choose };
  }

  describe('what it shows', () => {
    it('reads the catalog and what the person has only when it is made, and lists the rules by where they are, what they are on and what they say', async () => {
      const { rows } = await render();

      expect(catalog).toHaveBeenCalledOnce();
      expect(userPermissions).toHaveBeenCalledExactlyOnceWith(41);
      expect(rows()[0]).toContain('Administration › Basic › Company › Company');
      expect(rows()[0]).toContain('Edit');
      expect(rows()[0]).toContain('Allowed');
      expect(rows()[0]).toContain('Month-end close');
      expect(rows()[1]).toContain('Administration › Basic › User');
      expect(rows()[1]).toContain('Delete');
      expect(rows()[1]).toContain('Taken away');
      expect(rows()[1]).toContain('Left the company');
    });

    it('names a node the catalog does not have by its code, and says "All actions" for all', async () => {
      userPermissions.mockReturnValue(of({ version: 3, rules: [{ id: 5, node: 'administration.old-menu', action: 'all', effect: 'grant', reason: null }] }));
      const { rows } = await render();

      expect(rows()[0]).toContain('administration.old-menu');
      expect(rows()[0]).toContain('All actions');
    });

    it('says that a person has nothing directly when they have no rules', async () => {
      userPermissions.mockReturnValue(of({ version: 3, rules: [] }));
      const { element } = await render();

      expect(textOf(element)).toContain('Nothing is given or taken away directly');
      expect(textOf(element)).toContain('Add a rule below to change that.');
    });

    it('says why it could not be loaded, and loads again with Try again', async () => {
      catalog.mockReturnValueOnce(throwError(() => new ApiError(0, 'network_error', 'The server cannot be reached. Check your connection and try again.')));
      const { element, button, press, rows } = await render();
      expect(textOf(element)).toContain('Permissions could not be loaded');
      expect(textOf(element)).toContain('The server cannot be reached.');

      await press(button('Try again'));

      expect(rows()).toHaveLength(2);
      expect(catalog).toHaveBeenCalledTimes(2);
    });

    it('says under its heading that what is done here is done at once and is not part of Save', async () => {
      const { element } = await render();

      expect(textOf(element)).toContain('Given to Ada Lovelace directly');
      expect(textOf(element)).toContain('Adding or taking away a rule is done at once and is not part of Save.');
    });

    it('can only be read when the record is not being edited: no form, no way to take away, and still the effective view', async () => {
      const { element, button } = await render(false);

      expect(textOf(element)).not.toContain('Add a rule');
      expect(textOf(element)).not.toContain('not part of Save');
      expect(button('Remove, Edit on Administration › Basic › Company › Company')).toBeUndefined();
      expect(button('Effective permissions')).toBeTruthy();
    });
  });

  describe('adding a rule', () => {
    it('offers every node of the catalog by its path, with what it is, and finds by any part of the path', async () => {
      const { select, optionLabels, options, fixture } = await render();

      select('Where').click();
      fixture.detectChanges();
      await vi.waitFor(() => expect(options().length).toBeGreaterThan(20));

      expect(optionLabels().slice(0, 4)).toEqual(['Administration', 'Administration › Basic', 'Administration › Basic › Company', 'Administration › Basic › Company › Company']);
      expect(options()[0].textContent).toContain('Module: everything in it');
      expect(options()[3].textContent).toContain('Page');
      expect(options()[2].textContent).toContain('Menu: every page in it');

      const search = document.querySelector<HTMLInputElement>('.cdk-overlay-container input[type="search"], .cdk-overlay-container input[role="searchbox"], .cdk-overlay-container input') as HTMLInputElement;
      search.value = 'permissions';
      search.dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      expect(optionLabels()).toEqual(['Administration › Basic › Role › Role permissions']);
    });

    it('offers the actions of the place that was chosen, All actions first, and none before a place is chosen', async () => {
      const { select, choose, optionLabels, options, fixture } = await render();

      select('Action').click();
      fixture.detectChanges();
      await settle();
      expect(options()).toHaveLength(0);
      select('Action').click();

      await choose('Where', 'Administration › Basic › Role › Role permissions');
      select('Action').click();
      fixture.detectChanges();
      await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));

      expect(optionLabels()).toEqual(['All actions', 'View', 'Edit']);
    });

    it('forgets an action that the place that was chosen next does not have', async () => {
      const { select, choose, element } = await render();
      await choose('Where', 'Administration › Basic › Company › Company');
      await choose('Action', 'Delete');
      expect(textOf(select('Action'))).toContain('Delete');

      await choose('Where', 'Administration › Basic › Role › Role permissions');

      expect(textOf(element.querySelector('.fields') as HTMLElement)).toContain('Choose an action');
    });

    it('asks for a place and an action, and sends nothing until it has them', async () => {
      const { element, button, press } = await render();

      await press(button('Add rule'));

      // A select says its own words for what is missing.
      const said = () => textOf(element.querySelector('.fields') as HTMLElement).match(/This field is required\./g)?.length ?? 0;
      await vi.waitFor(() => expect(said()).toBe(2));
      expect(setUserRule).not.toHaveBeenCalled();
    });

    it('sends an allowing rule with the place, the action and no reason when none was given, says so, and shows the rules as they are now', async () => {
      const added: UserPermissionRule = { id: 3, node: ROLE, action: 'view', effect: 'grant', reason: null };
      setUserRule.mockReturnValue(of({ version: 3, rules: [...RULES, added] }));
      const { choose, button, press, toasts, rows, element } = await render();

      await choose('Where', 'Administration › Basic › Role › Role');
      await choose('Action', 'View');
      await press(button('Add rule'));

      await vi.waitFor(() => expect(setUserRule).toHaveBeenCalledExactlyOnceWith(41, { node: ROLE, action: 'view', effect: 'grant', reason: null }));
      await vi.waitFor(() => expect(rows()).toHaveLength(3));
      expect(toasts()).toEqual(['Rule added: allowed, View on Administration › Basic › Role › Role.']);
      // The form starts over, so that the next rule is not made from the last one.
      expect(textOf(element.querySelector('.fields') as HTMLElement)).toContain('Choose a page');
    });

    it('needs a reason to take a permission away, says so beside the reason, and sends it trimmed when there is one', async () => {
      setUserRule.mockReturnValue(of({ version: 3, rules: RULES }));
      const { choose, button, press, element, fixture } = await render();
      await choose('Where', 'Administration › Basic › Company › Company');
      await choose('Action', 'Delete');
      await press(buttonByName(element, 'Take away'));
      expect(textOf(element)).toContain('Why it is taken away: it is kept with the rule.');

      await press(button('Add rule'));
      await vi.waitFor(() => expect(textOf(element)).toContain('Reason is required.'));
      expect(setUserRule).not.toHaveBeenCalled();

      typeInto(fieldByLabel(element, 'Reason'), '  Left the finance team ');
      fixture.detectChanges();
      await press(button('Add rule'));

      await vi.waitFor(() => expect(setUserRule).toHaveBeenCalledExactlyOnceWith(41, { node: COMPANY, action: 'delete', effect: 'deny', reason: 'Left the finance team' }));
    });

    it('does not need a reason to allow, and says the rule that was there is replaced when the place and the action are the same', async () => {
      setUserRule.mockReturnValue(of({ version: 3, rules: RULES }));
      const { choose, button, press, toasts } = await render();

      await choose('Where', 'Administration › Basic › Company › Company');
      await choose('Action', 'Edit');
      await press(button('Add rule'));

      await vi.waitFor(() => expect(toasts()).toEqual(['Rule replaced: allowed, Edit on Administration › Basic › Company › Company.']));
    });

    it('answers the keyboard: Ctrl and Enter in the reason adds the rule instead of saving the record round it', async () => {
      setUserRule.mockReturnValue(of({ version: 3, rules: RULES }));
      const { choose, element, fixture } = await render();
      await choose('Where', 'Administration › Basic › Company › Company');
      await choose('Action', 'View');
      const reason = fieldByLabel(element, 'Reason');
      const outer = vi.fn();
      element.addEventListener('keydown', outer);

      reason.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', ctrlKey: true, bubbles: true, cancelable: true }));
      fixture.detectChanges();
      await settle();

      expect(setUserRule).toHaveBeenCalledOnce();
      expect(outer).not.toHaveBeenCalled();
    });

    it('puts what the server says about the place beside it, and everything else in an alert that stays', async () => {
      setUserRule.mockReturnValueOnce(throwError(() => new ApiError(422, 'permissions.unknown_node', 'The permissions could not be saved.', { node: ['This page is not in the catalog.'] })));
      setUserRule.mockReturnValueOnce(throwError(() => new ApiError(409, 'permissions.cannot_lock_yourself_out', 'You cannot take away your own permission to manage access.')));
      const { choose, button, press, element, toasts } = await render();
      await choose('Where', 'Administration › Basic › User › User access');
      await choose('Action', 'Edit');

      await press(button('Add rule'));
      await vi.waitFor(() => expect(textOf(element)).toContain('This page is not in the catalog.'));
      expect(element.querySelector('erp-alert')).toBeNull();

      await press(button('Add rule'));
      await vi.waitFor(() => expect(textOf(element)).toContain('You cannot take away your own permission to manage access.'));
      expect(toasts()).toEqual([]);
      // The choice is kept: the person may want to change it, not make it again.
      expect(textOf(element.querySelector('.fields') as HTMLElement)).toContain('User access');
    });
  });

  describe('taking a rule away', () => {
    it('asks first, with the place and what it means, does it at once, and shows the rules that are left', async () => {
      removeUserRule.mockReturnValue(of({ version: 3, rules: [RULES[1]] }));
      const { button, press, rows, toasts } = await render();

      await press(button('Remove, Edit on Administration › Basic › Company › Company'));

      expect(ask.mock.calls[0][0]).toMatchObject({
        title: 'Take this rule away?',
        message: 'Ada Lovelace no longer has Edit on Administration › Basic › Company › Company through this rule. What their roles give them does not change.',
        tone: 'danger',
      });
      await vi.waitFor(() => expect(removeUserRule).toHaveBeenCalledExactlyOnceWith(41, 1));
      await vi.waitFor(() => expect(rows()).toHaveLength(1));
      expect(toasts()).toEqual(['Rule taken away.']);
    });

    it('asks about giving back what was taken away in those words, with the reason it was taken away for', async () => {
      removeUserRule.mockReturnValue(of({ version: 3, rules: [RULES[0]] }));
      const { button, press, toasts } = await render();

      await press(button('Remove, Delete on Administration › Basic › User'));

      expect(ask.mock.calls[0][0]).toMatchObject({ title: 'Give back what was taken away?', confirmLabel: 'Give it back', tone: 'default' });
      expect(ask.mock.calls[0][0].message).toContain('The reason it was taken away was: Left the company.');
      await vi.waitFor(() => expect(toasts()).toEqual(['Delete on Administration › Basic › User is given back.']));
    });

    it('does nothing when the answer is no', async () => {
      ask.mockResolvedValue(false);
      const { button, press, rows } = await render();

      await press(button('Remove, Edit on Administration › Basic › Company › Company'));

      expect(removeUserRule).not.toHaveBeenCalled();
      expect(rows()).toHaveLength(2);
    });

    it('shows the words of the server when it refuses, in an alert that can be put away, and keeps the rules', async () => {
      removeUserRule.mockReturnValue(throwError(() => new ApiError(403, 'permissions.exceeds_yours', 'You cannot give back what you do not hold: administration.basic.users.user.delete.')));
      const { button, press, element, rows, toasts } = await render();

      await press(button('Remove, Delete on Administration › Basic › User'));

      await vi.waitFor(() => expect(textOf(element)).toContain('You cannot give back what you do not hold: administration.basic.users.user.delete.'));
      expect(rows()).toHaveLength(2);
      expect(toasts()).toEqual([]);

      await press(button('Dismiss'));
      expect(textOf(element)).not.toContain('You cannot give back');
    });
  });

  describe('what the person may do in the end', () => {
    it('opens in a full-screen view of its own, over the record, with the person\'s name and id', async () => {
      const { button, press } = await render();

      await press(button('Effective permissions'));

      expect(openModal).toHaveBeenCalledExactlyOnceWith(UserEffectiveView, expect.objectContaining({ title: 'Effective permissions', recordLabel: 'Ada Lovelace', mode: 'view', size: 'fullscreen', data: { userId: 41, name: 'Ada Lovelace' } }));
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
