import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { PERMISSION_CHECKER, PERMISSION_DENIED_BEHAVIOR, type DeniedBehavior, type PermissionChecker } from '../../permissions/permission';
import { TOOLTIP_SHOW_DELAY_MS } from '../../overlays/tooltip/tooltip';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { RowActions, type RowAction } from './row-actions';

const ACTIONS: readonly RowAction[] = [
  { id: 'view', label: 'View', icon: 'eye' },
  { id: 'edit', label: 'Edit', icon: 'pencil' },
  { id: 'deactivate', label: 'Deactivate', icon: 'ban' },
  { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger' },
];

/** The person's permissions, which the test changes as it goes. */
class Checker implements PermissionChecker {
  readonly granted = signal<ReadonlySet<string>>(new Set());
  can(permission: string): boolean {
    return this.granted().has(permission);
  }
}

@Component({
  imports: [RowActions],
  template: `
    <erp-row-actions
      [actions]="actions()"
      [context]="context()"
      [inlineCount]="inlineCount()"
      [whenDenied]="whenDenied()"
      (action)="chosen.push($event)"
    />
  `,
})
class Host {
  readonly actions = signal<readonly RowAction[]>(ACTIONS);
  readonly context = signal<string | undefined>('Acme Ltd');
  readonly inlineCount = signal<number | string>(2);
  readonly whenDenied = signal<DeniedBehavior | undefined>(undefined);
  readonly chosen: string[] = [];
}

describe('RowActions', () => {
  let checker: Checker;

  beforeEach(() => {
    checker = new Checker();
    TestBed.configureTestingModule({ providers: [{ provide: PERMISSION_CHECKER, useValue: checker }] });
  });

  /** Lets what was just done be drawn: the menu and the tooltip are created in one pass and render in the next. */
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  const inline = () => [...document.querySelectorAll<HTMLButtonElement>('erp-row-actions .slot button')];
  const inlineNames = () => inline().map((found) => found.getAttribute('aria-label'));
  const more = () => document.querySelector<HTMLButtonElement>('erp-row-actions erp-menu-button .trigger');
  const menuItems = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')];
  const menuLabels = () => menuItems().map((item) => item.textContent?.trim());
  const tips = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container erp-tooltip-panel')];

  describe('what it shows', () => {
    it('makes the first two actions buttons, and puts the rest in a menu', async () => {
      await render();

      expect(inlineNames()).toEqual(['View, Acme Ltd', 'Edit, Acme Ltd']);
      expect(more()?.getAttribute('aria-label')).toBe('More actions, Acme Ltd');

      more()?.click();
      await settle();
      expect(menuLabels()).toEqual(['Deactivate', 'Delete']);
    });

    it('adds the name of the row to the name of every action, so that a column of Edits can be told apart', async () => {
      const { fixture, host } = await render();

      host.context.set('Globex');
      fixture.detectChanges();

      expect(inlineNames()).toEqual(['View, Globex', 'Edit, Globex']);
      expect(more()?.getAttribute('aria-label')).toBe('More actions, Globex');
    });

    it('uses the plain names when it is not told the row', async () => {
      const { fixture, host } = await render();

      host.context.set(undefined);
      fixture.detectChanges();

      expect(inlineNames()).toEqual(['View', 'Edit']);
      expect(more()?.getAttribute('aria-label')).toBe('More actions');
    });

    it('has no menu when every action is a button, and only a menu when none is', async () => {
      const { fixture, host } = await render();

      host.inlineCount.set(4);
      fixture.detectChanges();
      expect(inline()).toHaveLength(4);
      expect(more()).toBeNull();

      host.inlineCount.set(0);
      fixture.detectChanges();
      expect(inline()).toHaveLength(0);
      more()?.click();
      await settle();
      expect(menuLabels()).toEqual(['View', 'Edit', 'Deactivate', 'Delete']);
    });

    it('takes a count that is written as text, and one that makes no sense for the usual two', async () => {
      const { fixture, host } = await render();

      host.inlineCount.set('3');
      fixture.detectChanges();
      expect(inline()).toHaveLength(3);

      host.inlineCount.set('many');
      fixture.detectChanges();
      expect(inline()).toHaveLength(2);

      host.inlineCount.set(-1);
      fixture.detectChanges();
      expect(inline()).toHaveLength(2);
    });

    it('leaves out an action that is hidden, and counts only what is shown', async () => {
      const { fixture, host } = await render();

      host.actions.set([{ ...ACTIONS[0], hidden: true }, ACTIONS[1], ACTIONS[2], ACTIONS[3]]);
      fixture.detectChanges();

      expect(inlineNames()).toEqual(['Edit, Acme Ltd', 'Deactivate, Acme Ltd']);
      more()?.click();
      await settle();
      expect(menuLabels()).toEqual(['Delete']);
    });

    it('writes the reason a menu entry is switched off under its name, where a tooltip cannot go, and gives it to a screen reader as the description', async () => {
      const { fixture, host } = await render();
      host.actions.set([ACTIONS[0], ACTIONS[1], { ...ACTIONS[3], disabled: 'It has branches' }, { ...ACTIONS[2], disabled: true }]);
      fixture.detectChanges();

      more()?.click();
      await settle();

      const [withReason, withoutReason] = menuItems();
      expect(withReason.querySelector('.item-label')?.textContent?.trim()).toBe('Delete');
      expect(document.getElementById(withReason.getAttribute('aria-describedby') ?? '')?.textContent?.trim()).toBe('It has branches');
      expect(withReason.getAttribute('aria-disabled')).toBe('true');
      expect(withoutReason.querySelector('.item-description')).toBeNull();
      expect(withoutReason.hasAttribute('aria-describedby')).toBe(false);
    });

    it('shows nothing at all when there is nothing to do', async () => {
      const { fixture, host } = await render();

      host.actions.set([]);
      fixture.detectChanges();

      expect(inline()).toHaveLength(0);
      expect(more()).toBeNull();
    });

    it('makes the menu button as small as the buttons, so a row does not grow for it', async () => {
      await render();

      expect(more()?.dataset['size']).toBe('sm');
    });

    it('sets a destructive action apart: filled in the danger colour as a button, and with a line above it in the menu', async () => {
      const { fixture, host } = await render();
      host.inlineCount.set(1);
      fixture.detectChanges();
      more()?.click();
      await settle();

      const items = menuItems();
      expect(items.map((item) => item.dataset['tone'])).toEqual(['default', 'default', 'danger']);
      expect(items[2].previousElementSibling?.getAttribute('role')).toBe('separator');
      expect(items[1].previousElementSibling?.getAttribute('role')).not.toBe('separator');

      host.actions.set([ACTIONS[3], ACTIONS[0]]);
      host.inlineCount.set(2);
      fixture.detectChanges();
      expect(inline()[0].dataset['variant']).toBe('danger');
      expect(inline()[1].dataset['variant']).toBe('ghost');
    });

    it('does not put a line above a destructive action that comes first in the menu, nor between two of them', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[3], id: 'remove-a' }, { ...ACTIONS[3], id: 'remove-b' }]);
      host.inlineCount.set(0);
      fixture.detectChanges();

      more()?.click();
      await settle();

      expect(document.querySelectorAll('.cdk-overlay-container [role="separator"]')).toHaveLength(0);
    });
  });

  describe('what it does', () => {
    it('says which action a button was pressed for', async () => {
      const { host } = await render();

      inline()[1].click();
      inline()[0].click();

      expect(host.chosen).toEqual(['edit', 'view']);
    });

    it('says which action a menu entry was chosen for', async () => {
      const { host } = await render();

      more()?.click();
      await settle();
      menuItems()[1].click();
      await settle();

      expect(host.chosen).toEqual(['delete']);
    });

    it('never fires an action that is switched off, as a button or in the menu', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[0], disabled: true }, { ...ACTIONS[1], disabled: 'It is in use' }, { ...ACTIONS[2], disabled: true }, ACTIONS[3]]);
      fixture.detectChanges();

      inline()[0].click();
      inline()[1].click();
      expect(inline().map((found) => found.disabled)).toEqual([true, true]);

      more()?.click();
      await settle();
      menuItems()[0].click();
      await settle();
      expect(menuItems()[0]?.getAttribute('aria-disabled')).toBe('true');

      expect(host.chosen).toEqual([]);
    });

    it('can still choose what is not switched off, beside what is', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[0], disabled: true }, ACTIONS[1]]);
      fixture.detectChanges();

      inline()[0].click();
      inline()[1].click();

      expect(host.chosen).toEqual(['edit']);
    });
  });

  describe('when an action is switched off', () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    const hover = (element: Element) => element.dispatchEvent(Object.assign(new Event('pointerenter', { bubbles: false }), { pointerType: 'mouse' }));
    const slot = (index: number) => document.querySelectorAll<HTMLElement>('erp-row-actions .slot')[index];
    const description = (element: Element) =>
      (element.getAttribute('aria-describedby') ?? '')
        .split(' ')
        .map((id) => document.getElementById(id)?.textContent)
        .filter(Boolean);

    async function wait(ms: number) {
      await vi.advanceTimersByTimeAsync(ms);
      await settle();
    }

    it('tells the person why, when the pointer rests on it', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[0], label: 'Delete', disabled: 'It has branches' }, ACTIONS[1]]);
      fixture.detectChanges();
      await settle();

      hover(slot(0));
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tips().map((tip) => tip.textContent)).toEqual(['It has branches']);
    });

    it('gives a screen reader the reason as the description of the button', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[0], disabled: 'It has branches' }, ACTIONS[1]]);
      fixture.detectChanges();
      await settle();

      expect(description(inline()[0])).toEqual(['It has branches']);
      expect(description(inline()[1])).toEqual(['Edit']);
    });

    it('says what an action is, when it is usable and the pointer rests on it', async () => {
      await render();

      hover(slot(1));
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tips().map((tip) => tip.textContent)).toEqual(['Edit']);
    });

    it('lets the pointer through the button to the place that says why', async () => {
      const { fixture, host } = await render();
      host.actions.set([{ ...ACTIONS[0], disabled: true }]);
      fixture.detectChanges();

      expect(slot(0).hasAttribute('data-disabled')).toBe(true);
      expect(slot(0).querySelector('button')?.disabled).toBe(true);
    });
  });

  describe('permissions', () => {
    const guarded: readonly RowAction[] = [
      { id: 'edit', label: 'Edit', icon: 'pencil', permission: 'company.edit' },
      { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', permission: 'company.delete' },
      { id: 'view', label: 'View', icon: 'eye' },
    ];

    it('hides what the person may not do, as the buttons do, and counts only what is left', async () => {
      const { fixture, host } = await render();

      host.actions.set(guarded);
      fixture.detectChanges();

      expect(inlineNames()).toEqual(['View, Acme Ltd']);
      expect(more()).toBeNull();
    });

    it('shows it when the permission comes, and takes it away when it goes', async () => {
      const { fixture, host } = await render();
      host.actions.set(guarded);
      fixture.detectChanges();

      checker.granted.set(new Set(['company.edit']));
      fixture.detectChanges();
      expect(inlineNames()).toEqual(['Edit, Acme Ltd', 'View, Acme Ltd']);

      checker.granted.set(new Set());
      fixture.detectChanges();
      expect(inlineNames()).toEqual(['View, Acme Ltd']);
    });

    it('shows it switched off, with the reason, when the policy is to disable', async () => {
      const { fixture, host } = await render();
      host.actions.set(guarded);
      host.whenDenied.set('disable');
      fixture.detectChanges();
      await settle();

      expect(inlineNames()).toEqual(['Edit, Acme Ltd', 'Delete, Acme Ltd']);
      expect(inline().map((found) => found.disabled)).toEqual([true, true]);
      expect(inline().map((found) => found.getAttribute('aria-describedby')).every(Boolean)).toBe(true);
      const reasons = inline().flatMap((found) => (found.getAttribute('aria-describedby') ?? '').split(' ').map((id) => document.getElementById(id)?.textContent));
      expect(reasons).toEqual([DEFAULT_UI_TEXT.noPermission, DEFAULT_UI_TEXT.noPermission]);
    });

    it('never fires what the person may not do, even when it is shown', async () => {
      const { fixture, host } = await render();
      host.actions.set(guarded);
      host.whenDenied.set('disable');
      fixture.detectChanges();

      inline()[0].click();
      inline()[1].click();

      expect(host.chosen).toEqual([]);
    });

    it('follows the policy of the application when it is not told otherwise', async () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          { provide: PERMISSION_CHECKER, useValue: checker },
          { provide: PERMISSION_DENIED_BEHAVIOR, useValue: 'disable' },
        ],
      });
      const { fixture, host } = await render();

      host.actions.set(guarded);
      fixture.detectChanges();

      expect(inlineNames()).toEqual(['Edit, Acme Ltd', 'Delete, Acme Ltd']);
    });
  });

  it('has no accessibility violations: buttons, a menu, a switched-off action, a destructive one, and the menu open', async () => {
    const { fixture, host, element } = await render();
    host.actions.set([ACTIONS[0], { ...ACTIONS[1], disabled: 'It is in use' }, ACTIONS[2], ACTIONS[3]]);
    fixture.detectChanges();
    await settle();
    await expectNoAxeViolations(element);

    more()?.click();
    await settle();
    await expectNoAxeViolations(document.body);
  });
});
