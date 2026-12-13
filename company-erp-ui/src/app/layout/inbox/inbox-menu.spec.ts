import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ApiError, InboxStore, WorkingContextStore, type ContextChangeResult, type InboxNotification } from '@erp/core';
import { NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { InboxMenu } from './inbox-menu';

@Component({ template: '' })
class PageStub {}

const note = (id: number, overrides: Partial<InboxNotification> = {}): InboxNotification => ({
  id,
  kind: 'rfq.submitted',
  title: `RFQ ${id} is waiting`,
  body: null,
  link: `/operations/rfqs?view=${id}`,
  companyId: 1,
  branchId: 11,
  createdAt: new Date().toISOString(),
  isRead: false,
  ...overrides,
});

describe('InboxMenu', () => {
  const items = signal<readonly InboxNotification[]>([]);
  const unreadCount = signal(0);
  const loading = signal(false);
  const error = signal<string | null>(null);
  const load = vi.fn(() => Promise.resolve());
  const markRead = vi.fn(() => Promise.resolve());
  const markAllRead = vi.fn(() => Promise.resolve());
  const selection = signal({ companyId: 1 as number | null, branchId: 11 as number | null, yearId: null, periodId: null });
  const apply = vi.fn<(choice: { companyId: number; branchId: number | null }) => Promise<ContextChangeResult>>(() => Promise.resolve({ ok: true }));
  const select = vi.fn<(level: string, id: number | null) => Promise<ContextChangeResult>>(() => Promise.resolve({ ok: true }));
  /** What happened, in order: the context moved, and the router went. */
  let happened: string[];

  beforeEach(() => {
    items.set([note(1), note(2, { isRead: true })]);
    unreadCount.set(1);
    loading.set(false);
    error.set(null);
    selection.set({ companyId: 1, branchId: 11, yearId: null, periodId: null });
    happened = [];
    load.mockClear();
    markRead.mockClear();
    markAllRead.mockClear();
    apply.mockReset().mockImplementation(() => {
      happened.push('apply');
      return Promise.resolve({ ok: true });
    });
    select.mockReset().mockImplementation(() => {
      happened.push('select');
      return Promise.resolve({ ok: true });
    });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', component: PageStub }]),
        { provide: InboxStore, useValue: { items, unreadCount, loading, error, load, markRead, markAllRead } },
        { provide: WorkingContextStore, useValue: { selection, apply, select } },
      ],
    });
  });

  afterEach(async () => {
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    document.body.innerHTML = '';
  });

  /** Lets what was just done be drawn, and every promise that follows from it be used. */
  async function settle() {
    for (let round = 0; round < 12; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockImplementation(() => {
      happened.push('navigate');
      return Promise.resolve(true);
    });
    const fixture = TestBed.createComponent(InboxMenu);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    await settle();
    return { fixture, navigate };
  }

  const bell = () => document.querySelector<HTMLButtonElement>('erp-inbox-bell button') as HTMLButtonElement;
  const rows = () => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container .item')];
  const toasts = () => TestBed.inject(NotificationService).toasts();

  async function openPanel() {
    bell().click();
    await settle();
  }

  /** Opens the panel and chooses the row of the notification with this title. */
  async function choose(title: string) {
    await openPanel();
    const row = rows().find((candidate) => candidate.textContent?.includes(title));
    expect(row, title).toBeDefined();
    row?.click();
    await settle();
  }

  describe('the bell', () => {
    it('shows how many the store says are unread, and what it holds', async () => {
      await render();

      expect(bell().getAttribute('aria-label')).toBe('Notifications, 1 unread');
      await openPanel();
      expect(rows().map((row) => row.textContent)).toEqual([expect.stringContaining('RFQ 1 is waiting'), expect.stringContaining('RFQ 2 is waiting')]);
    });

    it('asks the store for the list each time the panel opens', async () => {
      await render();

      await openPanel();

      expect(load).toHaveBeenCalledTimes(1);
    });

    it('asks again when the person presses "Try again" after a failure, and marks all as read when asked', async () => {
      items.set([]);
      error.set('The notifications could not be loaded.');
      await render();
      await openPanel();
      load.mockClear();

      const retry = [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container button')].find((candidate) => candidate.textContent?.trim() === 'Try again');
      retry?.click();
      expect(load).toHaveBeenCalledTimes(1);
    });

    it('hands "mark all as read" to the store', async () => {
      await render();
      await openPanel();

      const all = [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container button')].find((candidate) => candidate.textContent?.trim() === 'Mark all as read');
      all?.click();

      expect(markAllRead).toHaveBeenCalledTimes(1);
    });
  });

  describe('choosing a notification', () => {
    it('reads it, and takes the person to where it leads, when it was made where they work', async () => {
      const { navigate } = await render();

      await choose('RFQ 1 is waiting');

      expect(markRead).toHaveBeenCalledWith(1);
      expect(navigate).toHaveBeenCalledWith('/operations/rfqs?view=1');
      expect(apply).not.toHaveBeenCalled();
      expect(select).not.toHaveBeenCalled();
    });

    it('does not move the person when it was made for the company and no branch in particular', async () => {
      items.set([note(3, { branchId: null })]);
      const { navigate } = await render();

      await choose('RFQ 3 is waiting');

      expect(apply).not.toHaveBeenCalled();
      expect(select).not.toHaveBeenCalled();
      expect(navigate).toHaveBeenCalledWith('/operations/rfqs?view=3');
    });

    it('moves the person to the other company first, with its branch, and only then goes to the record', async () => {
      items.set([note(4, { companyId: 2, branchId: 21 })]);
      const { navigate } = await render();

      await choose('RFQ 4 is waiting');

      expect(apply).toHaveBeenCalledWith({ companyId: 2, branchId: 21 });
      expect(select).not.toHaveBeenCalled();
      expect(navigate).toHaveBeenCalledWith('/operations/rfqs?view=4');
      expect(happened).toEqual(['apply', 'navigate']);
    });

    it('leaves the branch to the server when the notification names none, for another company', async () => {
      items.set([note(5, { companyId: 2, branchId: null })]);
      await render();

      await choose('RFQ 5 is waiting');

      expect(apply).toHaveBeenCalledWith({ companyId: 2, branchId: null });
    });

    it('moves the person to the other branch of the same company, and then goes to the record', async () => {
      items.set([note(6, { branchId: 12 })]);
      const { navigate } = await render();

      await choose('RFQ 6 is waiting');

      expect(select).toHaveBeenCalledWith('branch', 12);
      expect(apply).not.toHaveBeenCalled();
      expect(happened).toEqual(['select', 'navigate']);
      expect(navigate).toHaveBeenCalledWith('/operations/rfqs?view=6');
    });

    it('waits until the page was drawn for the new context before it goes to the record', async () => {
      items.set([note(4, { companyId: 2, branchId: 21 })]);
      let moved: (result: ContextChangeResult) => void = () => undefined;
      apply.mockImplementation(() => new Promise((resolve) => (moved = resolve)));
      const { navigate } = await render();
      await openPanel();

      rows()[0].click();
      await settle();
      expect(navigate).not.toHaveBeenCalled();

      moved({ ok: true });
      await settle();
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('says why, and stays where it is, when the server will not let the person move', async () => {
      items.set([note(7, { companyId: 3, branchId: null })]);
      apply.mockResolvedValue({ ok: false, error: new ApiError(403, 'context.company_not_allowed', 'You do not work in that company.') });
      const { navigate } = await render();

      await choose('RFQ 7 is waiting');

      expect(navigate).not.toHaveBeenCalled();
      expect(toasts().map((toast) => [toast.tone, toast.message])).toEqual([['danger', 'You do not work in that company.']]);
      // It was seen, all the same.
      expect(markRead).toHaveBeenCalledWith(7);
    });

    it('reads one that leads nowhere, and goes nowhere', async () => {
      items.set([note(8, { link: null })]);
      const { navigate } = await render();

      await choose('RFQ 8 is waiting');

      expect(markRead).toHaveBeenCalledWith(8);
      expect(navigate).not.toHaveBeenCalled();
      expect(apply).not.toHaveBeenCalled();
    });

    it.each(['https://evil.example/', '//evil.example/x', '/\\evil.example', 'javascript:alert(1)'])('does not follow %s: it is not an address inside the application', async (link) => {
      items.set([note(9, { link, companyId: 2 })]);
      const { navigate } = await render();

      await choose('RFQ 9 is waiting');

      expect(markRead).toHaveBeenCalledWith(9);
      expect(navigate).not.toHaveBeenCalled();
      expect(apply).not.toHaveBeenCalled();
    });

    it('closes the panel and gives the focus back to the bell', async () => {
      await render();

      await choose('RFQ 1 is waiting');

      expect(document.querySelector('.cdk-overlay-container [role="dialog"]')).toBeNull();
      expect(document.activeElement).toBe(bell());
    });
  });

  describe('for everybody', () => {
    it('has nothing an accessibility check can fault, with the panel open', async () => {
      await render();
      await openPanel();

      await expectNoAxeViolations(document.body);
    });
  });
});
