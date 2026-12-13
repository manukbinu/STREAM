import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { InboxBell, type InboxItem } from './inbox-bell';

interface Told extends InboxItem {
  readonly link: string;
}

const NOW = Date.now();
const minutesAgo = (minutes: number): string => new Date(NOW - minutes * 60_000).toISOString();

const ITEMS: readonly Told[] = [
  { id: 1, title: 'RFQ 12 is waiting for you', body: 'Northwind sent it back for another look.', createdAt: minutesAgo(5), isRead: false, link: '/operations/rfqs?view=12' },
  { id: 2, title: 'RFQ 11 was approved', body: null, createdAt: minutesAgo(3 * 60), isRead: true, link: '/operations/rfqs?view=11' },
];

@Component({
  imports: [InboxBell],
  template: `
    <erp-inbox-bell
      [items]="items()"
      [unreadCount]="unreadCount()"
      [loading]="loading()"
      [error]="error()"
      (opened)="opened = opened + 1"
      (itemSelected)="chosen.push($event)"
      (markAllRead)="markedAll = markedAll + 1"
      (retry)="retried = retried + 1"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class Host {
  readonly items = signal<readonly Told[]>(ITEMS);
  readonly unreadCount = signal(1);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  opened = 0;
  markedAll = 0;
  retried = 0;
  readonly chosen: Told[] = [];
}

describe('InboxBell', () => {
  /** Lets what was just done be drawn: the panel is created in one pass and renders in the next. */
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance };
  }

  const bell = () => document.querySelector<HTMLButtonElement>('erp-inbox-bell button') as HTMLButtonElement;
  const count = () => document.querySelector<HTMLElement>('erp-inbox-bell .count');
  const panel = () => document.querySelector<HTMLElement>('.cdk-overlay-container [role="dialog"]');
  const rows = () => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container .item')];
  const markAll = () =>
    [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container button')].find((candidate) => candidate.textContent?.trim() === 'Mark all as read') as HTMLButtonElement;
  const words = (element: Element | null) => (element?.textContent ?? '').replace(/\s+/g, ' ').trim();

  async function open() {
    bell().click();
    await settle();
  }

  afterEach(async () => {
    // Whatever a test left open is closed, so that the next one starts from a page with no panel.
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    TestBed.resetTestingModule();
    document.body.innerHTML = '';
  });

  describe('the bell', () => {
    it('is a button named "Notifications" that says it opens a dialog', async () => {
      await render();

      expect(bell().getAttribute('aria-label')).toBe('Notifications, 1 unread');
      expect(bell().getAttribute('aria-haspopup')).toBe('dialog');
      expect(bell().getAttribute('aria-expanded')).toBe('false');
    });

    it('is named "Notifications" alone when nothing is unread, and draws no count', async () => {
      const { host, fixture } = await render();
      host.unreadCount.set(0);
      fixture.detectChanges();
      await settle();

      expect(bell().getAttribute('aria-label')).toBe('Notifications');
      expect(count()).toBeNull();
    });

    it('draws the count for the eye, and names the true number for a screen reader', async () => {
      const { host, fixture } = await render();
      host.unreadCount.set(7);
      fixture.detectChanges();
      await settle();

      expect(words(count())).toBe('7');
      expect(count()?.getAttribute('aria-hidden')).toBe('true');
      expect(bell().getAttribute('aria-label')).toBe('Notifications, 7 unread');
    });

    it('stops the count at 99+, and the name keeps the true number', async () => {
      const { host, fixture } = await render();
      host.unreadCount.set(99);
      fixture.detectChanges();
      await settle();
      expect(words(count())).toBe('99');

      host.unreadCount.set(100);
      fixture.detectChanges();
      await settle();
      expect(words(count())).toBe('99+');
      expect(bell().getAttribute('aria-label')).toBe('Notifications, 100 unread');
    });
  });

  describe('the panel', () => {
    it('opens on a click, is a dialog named "Notifications", and tells the screen that it was opened', async () => {
      const { host } = await render();
      expect(panel()).toBeNull();

      await open();

      expect(panel()).not.toBeNull();
      expect(panel()?.getAttribute('aria-label')).toBe('Notifications');
      expect(bell().getAttribute('aria-expanded')).toBe('true');
      expect(host.opened).toBe(1);
    });

    it('lists what the person was told: the title, what it says, how long ago, and the word for what is unread', async () => {
      await render();
      await open();

      expect(rows()).toHaveLength(2);
      expect(words(rows()[0])).toContain('RFQ 12 is waiting for you');
      expect(words(rows()[0])).toContain('Northwind sent it back for another look.');
      expect(words(rows()[0])).toContain('5 min ago');
      expect(words(rows()[0])).toContain('Unread');
      expect(words(rows()[1])).toContain('RFQ 11 was approved');
      expect(words(rows()[1])).toContain('3 h ago');
      expect(words(rows()[1])).not.toContain('Unread');
    });

    it('marks what is unread with a dot that is not the only sign of it', async () => {
      await render();
      await open();

      expect(rows()[0].hasAttribute('data-unread')).toBe(true);
      expect(rows()[1].hasAttribute('data-unread')).toBe(false);
      expect(rows()[0].querySelector('.dot')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('gives the moment of each as a machine-readable time', async () => {
      await render();
      await open();

      expect(rows()[0].querySelector('time')?.getAttribute('datetime')).toBe(ITEMS[0].createdAt);
    });

    it('closes when an item is chosen, gives the item back as it was given, and puts the focus back on the bell', async () => {
      const { host } = await render();
      await open();

      rows()[0].click();
      await settle();

      expect(host.chosen).toEqual([ITEMS[0]]);
      expect(host.chosen[0].link).toBe('/operations/rfqs?view=12');
      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(bell());
    });

    it('asks to mark all as read, and stays open so the person sees them become read', async () => {
      const { host } = await render();
      await open();

      markAll().click();
      await settle();

      expect(host.markedAll).toBe(1);
      expect(panel()).not.toBeNull();
    });

    it('has nothing to mark when nothing is unread', async () => {
      const { host, fixture } = await render();
      host.unreadCount.set(0);
      fixture.detectChanges();
      await open();

      expect(markAll().disabled).toBe(true);
    });

    it('closes on Escape and gives the focus back to the bell', async () => {
      await render();
      await open();

      (document.activeElement as Element).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();

      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(bell());
    });

    it('says there is nothing, in words, when there is nothing', async () => {
      const { host, fixture } = await render();
      host.items.set([]);
      host.unreadCount.set(0);
      fixture.detectChanges();
      await open();

      expect(rows()).toHaveLength(0);
      expect(words(panel())).toContain('You are all caught up.');
    });

    it('says it is loading while it has nothing to show, and says so to a screen reader', async () => {
      const { host, fixture } = await render();
      host.items.set([]);
      host.loading.set(true);
      fixture.detectChanges();
      await open();

      expect(panel()?.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(words(panel())).toContain('Loading');
      expect(words(panel())).not.toContain('You are all caught up.');
    });

    it('keeps what it has on screen while it asks again, and says only that it is busy', async () => {
      const { host, fixture } = await render();
      host.loading.set(true);
      fixture.detectChanges();
      await open();

      expect(rows()).toHaveLength(2);
      expect(panel()?.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(panel()?.querySelectorAll('erp-skeleton')).toHaveLength(0);
    });

    it('says why it failed, in an alert, and asks again when the person presses the button', async () => {
      const { host, fixture } = await render();
      host.items.set([]);
      host.error.set('The notifications could not be loaded.');
      fixture.detectChanges();
      await open();

      expect(panel()?.querySelector('[role="alert"]')).not.toBeNull();
      expect(words(panel())).toContain('The notifications could not be loaded.');
      expect(words(panel())).not.toContain('You are all caught up.');

      const retry = [...(panel()?.querySelectorAll('button') ?? [])].find((candidate) => candidate.textContent?.trim() === 'Try again');
      retry?.click();

      expect(host.retried).toBe(1);
    });

    it('keeps what it has on show under the failure when asking again did not work', async () => {
      const { host, fixture } = await render();
      host.error.set('The notifications could not be loaded.');
      fixture.detectChanges();
      await open();

      expect(panel()?.querySelector('[role="alert"]')).not.toBeNull();
      expect(rows()).toHaveLength(2);
    });

    it('is sent again to the screen each time it is opened, so it is asked for what is new', async () => {
      const { host } = await render();
      await open();
      bell().click();
      await settle();
      expect(panel()).toBeNull();

      await open();

      expect(host.opened).toBe(2);
    });
  });

  describe('for everybody', () => {
    it('has nothing an accessibility check can fault: shut, open with items, empty, loading and failed', async () => {
      const { host, fixture } = await render();
      await expectNoAxeViolations(document.body);

      await open();
      await expectNoAxeViolations(document.body);

      host.items.set([]);
      host.unreadCount.set(0);
      fixture.detectChanges();
      await settle();
      await expectNoAxeViolations(document.body);

      host.loading.set(true);
      fixture.detectChanges();
      await settle();
      await expectNoAxeViolations(document.body);

      host.loading.set(false);
      host.error.set('The notifications could not be loaded.');
      fixture.detectChanges();
      await settle();
      await expectNoAxeViolations(document.body);
    });
  });
});
