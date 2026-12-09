import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Icon } from '../../components/icon/icon';
import { ModalService } from '../../modal/modal-service';
import { TYPEAHEAD_PAUSE_MS } from '../internal/list-navigation';
import { MenuButton, type MenuButtonVariant, type MenuItem } from './menu-button';

const ITEMS: readonly MenuItem[] = [
  { id: 'profile', label: 'Your profile', icon: 'user' },
  { id: 'password', label: 'Change password', icon: 'key-round' },
  { id: 'archive', label: 'Archive', disabled: true },
  { id: 'logout', label: 'Log out', icon: 'log-out', tone: 'danger', separatorBefore: true },
];

@Component({
  imports: [MenuButton, Icon],
  template: `
    <erp-menu-button
      label="Account menu"
      [items]="items()"
      [heading]="heading()"
      [description]="description()"
      [variant]="variant()"
      (itemSelected)="chosen($event)"
    >
      @if (content()) {
        <span class="avatar">AL</span>
      }
    </erp-menu-button>
    <button type="button" class="outside">Outside</button>
  `,
})
class Host {
  readonly items = signal<readonly MenuItem[]>(ITEMS);
  readonly heading = signal<string | undefined>(undefined);
  readonly description = signal<string | undefined>(undefined);
  readonly variant = signal<MenuButtonVariant | undefined>(undefined);
  readonly content = signal(false);
  readonly selected: string[] = [];
  /** What had focus at the moment an item was reported. */
  readonly focusAtChoice: (Element | null)[] = [];

  chosen(id: string): void {
    this.selected.push(id);
    this.focusAtChoice.push(document.activeElement);
  }
}

@Component({ imports: [MenuButton], template: `<erp-menu-button label="Row actions" [items]="items" />` })
class InModal {
  readonly items = ITEMS;
}

describe('MenuButton', () => {
  /** Lets what was just done be drawn: the menu is created in one pass and renders in the next. */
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
    return { fixture, host: fixture.componentInstance };
  }

  const trigger = () => document.querySelector<HTMLButtonElement>('erp-menu-button .trigger') as HTMLButtonElement;
  const menu = () => document.querySelector<HTMLElement>('.cdk-overlay-container [role="menu"]');
  const items = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')];
  const labels = () => items().map((item) => item.textContent?.trim());
  const focusedLabel = () => (document.activeElement as HTMLElement | null)?.textContent?.trim();
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };

  async function open() {
    trigger().click();
    await settle();
  }

  describe('the button', () => {
    it('is a button named by its label that says it opens a menu', async () => {
      await render();

      expect(trigger().type).toBe('button');
      expect(trigger().getAttribute('aria-label')).toBe('Account menu');
      expect(trigger().getAttribute('aria-haspopup')).toBe('menu');
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
      expect(trigger().hasAttribute('aria-controls')).toBe(false);
      expect(menu()).toBeNull();
    });

    it('shows what is put inside it, and has nothing there for the three dots to give way to when nothing is', async () => {
      const { host, fixture } = await render();
      const content = () => trigger().querySelector('.content') as HTMLElement;
      expect(content().children).toHaveLength(0);
      expect(content().textContent).toBe('');
      expect(trigger().querySelector('.dots')).not.toBeNull();

      host.content.set(true);
      fixture.detectChanges();

      expect(content().querySelector('.avatar')?.textContent).toBe('AL');
    });

    it.each<MenuButtonVariant>(['icon', 'ghost', 'plain'])('wears the %s look when it is asked to', async (variant) => {
      const { host, fixture } = await render();
      expect(trigger().hasAttribute('data-variant')).toBe(false);

      host.variant.set(variant);
      fixture.detectChanges();

      expect(trigger().dataset['variant']).toBe(variant);
    });
  });

  describe('opening', () => {
    it('opens on a click with the menu named like the button, and points the button at it', async () => {
      await render();

      await open();

      expect(trigger().getAttribute('aria-expanded')).toBe('true');
      expect(menu()?.getAttribute('aria-label')).toBe('Account menu');
      expect(trigger().getAttribute('aria-controls')).toBe(menu()?.id);
      expect(labels()).toEqual(['Your profile', 'Change password', 'Archive', 'Log out']);
    });

    it('puts the focus on the first item', async () => {
      await render();

      await open();

      expect(document.activeElement).toBe(items()[0]);
    });

    it('opens on the first item with the Down arrow and on the last with the Up arrow', async () => {
      await render();

      const down = press(trigger(), 'ArrowDown');
      await settle();
      expect(down.defaultPrevented).toBe(true);
      expect(focusedLabel()).toBe('Your profile');

      press(document.activeElement as Element, 'Escape');
      await settle();

      press(trigger(), 'ArrowUp');
      await settle();
      expect(focusedLabel()).toBe('Log out');
    });

    it('leaves the arrows alone when a modifier is held, and Enter and Space to the button itself', async () => {
      await render();

      press(trigger(), 'ArrowDown', { altKey: true });
      press(trigger(), 'Enter');
      press(trigger(), ' ');
      await settle();

      expect(menu()).toBeNull();
    });

    it('closes on a second click of the button', async () => {
      await render();
      await open();

      trigger().click();
      await settle();

      expect(menu()).toBeNull();
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
    });

    it('draws a heading and a description above the items, outside the menu, which holds only items', async () => {
      const { host, fixture } = await render();
      host.heading.set('Ada Lovelace');
      host.description.set('ada@example.com');
      fixture.detectChanges();

      await open();

      const header = document.querySelector('.cdk-overlay-container .header') as HTMLElement;
      expect(header.querySelector('.heading')?.textContent).toBe('Ada Lovelace');
      expect(header.querySelector('.description')?.textContent).toBe('ada@example.com');
      expect(menu()?.contains(header)).toBe(false);
      expect([...(menu()?.children ?? [])].every((child) => ['menuitem', 'separator'].includes(child.getAttribute('role') ?? ''))).toBe(true);
    });

    it('draws no header when there is neither a heading nor a description', async () => {
      await render();

      await open();

      expect(document.querySelector('.cdk-overlay-container .header')).toBeNull();
    });

    it('draws a line above an item that asks for one, never above the first', async () => {
      const { host, fixture } = await render();
      host.items.set([{ id: 'a', label: 'A', separatorBefore: true }, ...ITEMS]);
      fixture.detectChanges();

      await open();

      const children = [...(menu()?.children ?? [])].map((child) => child.getAttribute('role'));
      expect(children).toEqual(['menuitem', 'menuitem', 'menuitem', 'menuitem', 'separator', 'menuitem']);
    });

    it('marks an item that cannot be taken back, and an item that is off', async () => {
      await render();

      await open();

      expect(items()[3].dataset['tone']).toBe('danger');
      expect(items()[0].dataset['tone']).toBe('default');
      expect(items()[2].getAttribute('aria-disabled')).toBe('true');
    });
  });

  describe('moving through the items', () => {
    it('moves the focus with the arrows, skipping what is disabled, and goes round the ends', async () => {
      await render();
      await open();

      press(document.activeElement as Element, 'ArrowDown');
      expect(focusedLabel()).toBe('Change password');

      press(document.activeElement as Element, 'ArrowDown'); // Archive is disabled
      expect(focusedLabel()).toBe('Log out');

      press(document.activeElement as Element, 'ArrowDown');
      expect(focusedLabel()).toBe('Your profile');

      press(document.activeElement as Element, 'ArrowUp');
      expect(focusedLabel()).toBe('Log out');
    });

    it('goes to the first and last items with Home and End', async () => {
      await render();
      await open();

      press(document.activeElement as Element, 'End');
      expect(focusedLabel()).toBe('Log out');

      press(document.activeElement as Element, 'Home');
      expect(focusedLabel()).toBe('Your profile');
    });

    it('jumps to an item by typing, and says it handled the key', async () => {
      vi.useFakeTimers();
      try {
        await render();
        await open();

        const event = press(document.activeElement as Element, 'c');
        expect(focusedLabel()).toBe('Change password');
        expect(event.defaultPrevented).toBe(true);

        vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
        press(document.activeElement as Element, 'l');
        expect(focusedLabel()).toBe('Log out');
      } finally {
        vi.useRealTimers();
      }
    });

    it('leaves a key with Ctrl alone', async () => {
      await render();
      await open();

      const event = press(document.activeElement as Element, 'c', { ctrlKey: true });

      expect(event.defaultPrevented).toBe(false);
      expect(focusedLabel()).toBe('Your profile');
    });
  });

  describe('choosing', () => {
    it('reports the id of the item, closes the menu, and has given the focus back before it says so', async () => {
      const { host } = await render();
      await open();

      items()[1].click();
      await settle();

      expect(host.selected).toEqual(['password']);
      expect(menu()).toBeNull();
      expect(document.activeElement).toBe(trigger());
      // An action that moves the focus (it opens a modal) must find it already back on the button, not take it from the action.
      expect(host.focusAtChoice).toEqual([trigger()]);
    });

    it('does nothing for an item that is disabled', async () => {
      const { host } = await render();
      await open();

      items()[2].click();
      await settle();

      expect(host.selected).toEqual([]);
      expect(menu()).not.toBeNull();
    });
  });

  describe('closing', () => {
    it('closes on Escape and gives the focus back to the button', async () => {
      const { host } = await render();
      await open();
      press(document.activeElement as Element, 'ArrowDown');

      const event = press(document.activeElement as Element, 'Escape');
      await settle();

      expect(menu()).toBeNull();
      expect(event.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(trigger());
      expect(host.selected).toEqual([]);
    });

    it('closes on Tab, with the focus on the button so that Tab goes on from it', async () => {
      await render();
      await open();

      const event = press(document.activeElement as Element, 'Tab');
      await settle();

      expect(menu()).toBeNull();
      expect(event.defaultPrevented).toBe(false);
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on a click anywhere else, and leaves the focus where the person put it', async () => {
      await render();
      await open();
      const outside = document.querySelector('.outside') as HTMLElement;

      outside.focus();
      outside.click();
      await settle();

      expect(menu()).toBeNull();
      expect(document.activeElement).toBe(outside);
    });

    it('forgets which item was active, so that it opens on the first again', async () => {
      await render();
      await open();
      press(document.activeElement as Element, 'End');
      press(document.activeElement as Element, 'Escape');
      await settle();

      await open();

      expect(focusedLabel()).toBe('Your profile');
    });
  });

  describe('in a modal', () => {
    let modals: ModalService;

    beforeEach(() => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      modals = TestBed.inject(ModalService);
    });

    afterEach(async () => {
      modals.closeAll();
      await settle();
      vi.restoreAllMocks();
    });

    it('opens above the modal, closes on Escape without closing it, and gives the focus back to its button', async () => {
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      const button = trigger();
      button.focus();
      button.click();
      await settle();
      const container = document.querySelector('.cdk-overlay-container') as HTMLElement;
      expect([...container.querySelectorAll('erp-modal, erp-popover-panel')].map((element) => element.tagName.toLowerCase())).toEqual([
        'erp-modal',
        'erp-popover-panel',
      ]);

      press(document.activeElement as Element, 'Escape');
      await settle();

      expect(menu()).toBeNull();
      expect(container.querySelectorAll('erp-modal')).toHaveLength(1);
      expect(ref.closing()).toBe(false);
      expect(document.activeElement).toBe(button);
    });
  });

  describe('accessibility', () => {
    it('has no axe violations while closed', async () => {
      const { host, fixture } = await render();
      host.content.set(true);
      fixture.detectChanges();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations while open, with a heading, a line, a disabled item and one that is dangerous', async () => {
      const { host, fixture } = await render();
      host.heading.set('Ada Lovelace');
      host.description.set('ada@example.com');
      fixture.detectChanges();
      await open();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations while open without a header', async () => {
      await render();
      await open();

      await expectNoAxeViolations(document.body);
    });
  });
});
