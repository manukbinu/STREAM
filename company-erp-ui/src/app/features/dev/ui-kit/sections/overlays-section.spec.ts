import { TestBed } from '@angular/core/testing';
import { ModalService, NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitOverlaysSection } from './overlays-section';

describe('KitOverlaysSection', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitOverlaysSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const demo = (name: string) => [...element.querySelectorAll<HTMLButtonElement>('.demos__item button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
    return { fixture, element, demo, result: () => element.querySelector('.label[aria-live]')?.textContent?.trim() };
  }

  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const drawer = () => overlay().querySelector<HTMLElement>('erp-drawer .panel');

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    await settle();
    // A drawer that a test left open is closed through its own button.
    overlay()?.querySelector<HTMLButtonElement>('erp-drawer .close button')?.click();
    await settle();
    vi.restoreAllMocks();
  });

  it('has a card for the drawer, after the others', async () => {
    const { element } = await render();

    const titles = [...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim());
    expect(titles.at(-1)).toBe('Drawer');
    expect(titles).toContain('Select');
    expect(titles).toContain('Popover');
  });

  describe('the print and export menu', () => {
    const card = (element: HTMLElement) =>
      [...element.querySelectorAll(':scope > erp-card')].find((candidate) => candidate.querySelector('.title')?.textContent?.trim() === 'Print and export menu') as HTMLElement;
    const menus = (element: HTMLElement) => [...card(element).querySelectorAll<HTMLButtonElement>('erp-export-menu button.trigger')];
    const entries = () => [...overlay().querySelectorAll<HTMLButtonElement>('[role="menuitem"]')];
    const choose = async (name: string) => {
      entries().find((entry) => entry.textContent?.trim().startsWith(name))?.click();
      await settle();
    };
    const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

    it('is a card of its own, with a menu for each of its cases and none where the person may do neither', async () => {
      const { element } = await render();

      const titles = [...element.querySelectorAll(':scope > erp-card')].map((candidate) => candidate.querySelector('.title')?.textContent?.trim());
      expect(titles.indexOf('Print and export menu')).toBeGreaterThan(titles.indexOf('Inbox bell'));
      expect(titles.indexOf('Print and export menu')).toBeLessThan(titles.indexOf('Drawer'));
      expect(menus(element).map((menu) => menu.getAttribute('aria-label'))).toEqual([
        'Print or export items',
        'Print or export the suppliers',
        'Print or export the units',
        'Print or export a long list',
        'Print or export a blocked tab',
      ]);
    });

    it('offers what the person may do', async () => {
      const { element } = await render();
      const offered = async (index: number) => {
        menus(element)[index].click();
        await settle();
        const names = entries().map((entry) => entry.textContent?.trim().replace(/\s+/g, ' '));
        menus(element)[index].click();
        await settle();
        return names;
      };

      expect(await offered(0)).toEqual(['Print', 'Download PDF', 'Download Excel']);
      expect(await offered(1)).toEqual(['Print']);
      expect(await offered(2)).toEqual(['Download PDF', 'Download Excel']);
    });

    it('asks for what the list shows without its paging, and says what it asked for', async () => {
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
      const { element } = await render();
      menus(element)[0].click();
      await settle();

      await choose('Download Excel');
      await vi.advanceTimersByTimeAsync(700);
      await settle();
      vi.useRealTimers();

      expect(card(element).textContent).toContain('Download: /demo/items/export?sortBy=code&sortDirection=asc&search=bolt&status=active&format=xlsx');
      expect(card(element).textContent).not.toContain('pageSize');
      expect(toasts()).toContain('Saved as Items.xlsx.');
    });

    it('says why in the server\'s words when the list is too long, and when the browser blocks the tab', async () => {
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
      const { element } = await render();

      menus(element)[3].click();
      await settle();
      await choose('Download PDF');
      await vi.advanceTimersByTimeAsync(700);
      await settle();
      expect(toasts()).toContain('The list has 12,000 rows, and at most 5,000 can be put in a file. Narrow it by search or by the filters.');

      menus(element)[4].click();
      await settle();
      await choose('Print');
      await vi.advanceTimersByTimeAsync(700);
      await settle();
      vi.useRealTimers();
      expect(toasts().some((message) => message.startsWith('Your browser did not open a new tab'))).toBe(true);
    });

    it('has nothing an accessibility check can fault, with a menu open', async () => {
      const { element } = await render();
      menus(element)[0].click();
      await settle();

      await expectNoAxeViolations(document.body);
    });
  });

  describe('the inbox bell', () => {
    const card = (element: HTMLElement) =>
      [...element.querySelectorAll(':scope > erp-card')].find((candidate) => candidate.querySelector('.title')?.textContent?.trim() === 'Inbox bell') as HTMLElement;
    const bells = (element: HTMLElement) => [...card(element).querySelectorAll<HTMLButtonElement>('erp-inbox-bell button')];
    const rows = () => [...overlay().querySelectorAll<HTMLButtonElement>('.item')];

    it('is a card of its own, before the drawer, with a bell for each of its states', async () => {
      const { element } = await render();

      const titles = [...element.querySelectorAll(':scope > erp-card')].map((candidate) => candidate.querySelector('.title')?.textContent?.trim());
      expect(titles.indexOf('Inbox bell')).toBeGreaterThan(titles.indexOf('Popover'));
      expect(titles.indexOf('Inbox bell')).toBeLessThan(titles.indexOf('Drawer'));
      expect(bells(element).map((bell) => bell.getAttribute('aria-label'))).toEqual([
        'Notifications, 2 unread',
        'Notifications, 250 unread',
        'Notifications',
        'Notifications',
        'Notifications',
      ]);
    });

    it('lists what was told, reads the one that is chosen, and closes', async () => {
      const { element } = await render();

      bells(element)[0].click();
      await settle();
      expect(rows()).toHaveLength(3);

      rows()[0].click();
      await settle();

      expect(overlay().querySelector('[role="dialog"]')).toBeNull();
      expect(bells(element)[0].getAttribute('aria-label')).toBe('Notifications, 1 unread');
      expect(card(element).textContent).toContain('is read now');
    });

    it('marks all as read and keeps the panel open, and can be made unread again', async () => {
      const { element } = await render();
      bells(element)[0].click();
      await settle();

      const markAll = [...overlay().querySelectorAll<HTMLButtonElement>('button')].find((candidate) => candidate.textContent?.trim() === 'Mark all as read');
      markAll?.click();
      await settle();

      expect(overlay().querySelector('[role="dialog"]')).not.toBeNull();
      expect(bells(element)[0].getAttribute('aria-label')).toBe('Notifications');

      const again = [...card(element).querySelectorAll<HTMLButtonElement>('button')].find((candidate) => candidate.textContent?.trim() === 'Make them unread again');
      again?.click();
      await settle();
      expect(bells(element)[0].getAttribute('aria-label')).toBe('Notifications, 2 unread');
    });

    it('says it is loading, and says it failed, in the panels of the bells that show those', async () => {
      const { element } = await render();

      bells(element)[3].click();
      await settle();
      expect(overlay().querySelector('[role="dialog"] [aria-busy="true"]')).not.toBeNull();
      bells(element)[3].click();
      await settle();

      bells(element)[4].click();
      await settle();
      expect(overlay().querySelector('[role="dialog"] [role="alert"]')?.textContent).toContain('The notifications could not be loaded.');
    });

    it('has nothing an accessibility check can fault, with a panel open', async () => {
      const { element } = await render();
      bells(element)[0].click();
      await settle();

      await expectNoAxeViolations(document.body);
    });
  });

  describe('the drawer demonstrations', () => {
    it.each([
      ['From the end', 'end', 'md'],
      ['From the start', 'start', 'sm'],
      ['From the bottom', 'bottom', 'md'],
      ['Large', 'end', 'lg'],
      ['Full width', 'end', 'full'],
    ])('opens %s as a sheet from the %s at size %s', async (name, side, size) => {
      const { demo } = await render();

      demo(name).click();
      await settle();

      expect(drawer()?.dataset['side']).toBe(side);
      expect(drawer()?.dataset['size']).toBe(size);
    });

    it('has a form in it, and a footer, and focus on the first field', async () => {
      const { demo } = await render();

      demo('From the end').click();
      await settle();

      expect(overlay().querySelector('erp-drawer erp-text-input')).not.toBeNull();
      expect(overlay().querySelector('erp-drawer .footer')?.textContent).toContain('Apply');
      expect(document.activeElement).toBe(overlay().querySelector('erp-drawer input'));
    });

    it('says how it was closed, and gives focus back to its button', async () => {
      const { demo, result, fixture } = await render();
      demo('From the end').focus(); // a press puts the focus on the button; a click made by a test does not
      demo('From the end').click();
      await settle();

      (overlay().querySelector('erp-drawer .footer .button[data-variant="primary"]') as HTMLButtonElement).click();
      await settle();
      fixture.detectChanges();

      expect(drawer()).toBeNull();
      expect(result()).toContain('From the end: closed with "applied".');
      expect(document.activeElement).toBe(demo('From the end'));
    });

    it('says it was dismissed when Escape closes it', async () => {
      const { demo, result, fixture } = await render();
      demo('From the start').click();
      await settle();

      (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();
      fixture.detectChanges();

      expect(drawer()).toBeNull();
      expect(result()).toContain('From the start: dismissed, nothing applied.');
    });

    it('opens a list above the drawer, and Escape closes the list before the drawer', async () => {
      const { demo } = await render();
      demo('From the end').click();
      await settle();

      const statuses = [...overlay().querySelectorAll<HTMLElement>('erp-multi-select')].find((field) => field.textContent?.includes('Statuses')) as HTMLElement;
      const trigger = statuses.querySelector('.trigger') as HTMLButtonElement;
      trigger.focus();
      trigger.click();
      await settle();
      expect(overlay().querySelector('[role="listbox"]')).not.toBeNull();

      trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();
      expect(overlay().querySelector('[role="listbox"]')).toBeNull();
      expect(drawer()).not.toBeNull();
    });

    it('asks a question from the drawer as a modal over it, and the drawer is still there after "no"', async () => {
      const { demo } = await render();
      demo('Ask a question').click();
      await settle();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-drawer button')].find((button) => button.textContent?.includes('Reset everything')) as HTMLButtonElement).click();
      await settle();
      expect(overlay().querySelector('erp-modal')).not.toBeNull();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-modal button')].find((button) => button.textContent?.trim() === 'Keep them') as HTMLButtonElement).click();
      await settle();

      expect(overlay().querySelector('erp-modal')).toBeNull();
      expect(drawer()).not.toBeNull();
    });

    it('refuses a drawer from inside a modal, and says why', async () => {
      const { demo } = await render();
      demo('From inside a modal').click();
      await settle();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-modal button')].find((button) => button.textContent?.includes('Open a drawer from here')) as HTMLButtonElement).click();
      await settle();

      expect(drawer()).toBeNull();
      expect(overlay().querySelector('erp-modal erp-alert')?.textContent).toContain('A drawer cannot be opened over a modal');
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations with a drawer open', async () => {
    const { demo } = await render();
    demo('From the end').click();
    await settle();

    await expectNoAxeViolations(document.body);
  });
});
