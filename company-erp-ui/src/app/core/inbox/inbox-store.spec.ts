import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { AuthService } from '../auth/auth-service';
import { INBOX_POLL_MS, InboxStore, type InboxNotification } from './inbox-store';

const LIST = '/api/v1/me/notifications';
const COUNT = '/api/v1/me/notifications/unread-count';

const note = (id: number, isRead = false, overrides: Partial<InboxNotification> = {}): InboxNotification => ({
  id,
  kind: 'rfq.submitted',
  title: `RFQ ${id} is waiting`,
  body: null,
  link: `/operations/rfqs?view=${id}`,
  companyId: 1,
  branchId: null,
  createdAt: '2026-12-12T08:00:00+00:00',
  isRead,
  ...overrides,
});

describe('InboxStore', () => {
  const ready = signal(false);
  let visibility: 'visible' | 'hidden' = 'visible';

  beforeEach(() => {
    ready.set(false);
    visibility = 'visible';
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => visibility });
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: AuthService, useValue: { isReady: () => ready() } }],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    delete (document as { visibilityState?: unknown }).visibilityState;
    TestBed.inject(HttpTestingController).verify();
  });

  const http = () => TestBed.inject(HttpTestingController);

  /**
   * Lets the answers that were flushed be used. `vi.waitFor` is not used here: with fake timers it moves the clock on, and what these tests measure is the clock.
   */
  async function settle() {
    for (let round = 0; round < 12; round++) {
      await Promise.resolve();
    }
  }

  /** The store, with the person signed in and the first count answered. */
  async function signedIn(count = 2) {
    const store = TestBed.inject(InboxStore);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    http().expectOne(COUNT).flush({ count });
    await settle();
    return store;
  }

  /** The list asked for and answered. */
  async function listed(store: InboxStore, items: readonly InboxNotification[], unreadCount: number) {
    const loading = store.load();
    http().expectOne((request) => request.url === LIST && request.params.get('take') === '30').flush({ unreadCount, items });
    await loading;
  }

  describe('the count', () => {
    it('is nothing, and asks nothing, until the person is signed in', () => {
      const store = TestBed.inject(InboxStore);
      TestBed.tick();

      expect(store.unreadCount()).toBe(0);
      expect(store.items()).toEqual([]);
      http().expectNone(COUNT);
    });

    it('is asked for as the person signs in, and held', async () => {
      const store = await signedIn(3);

      expect(store.unreadCount()).toBe(3);
    });

    it('is asked for again every minute, and not before', async () => {
      await signedIn(2);

      vi.advanceTimersByTime(INBOX_POLL_MS - 1);
      http().expectNone(COUNT);

      vi.advanceTimersByTime(1);
      http().expectOne(COUNT).flush({ count: 4 });
      await settle();
      expect(TestBed.inject(InboxStore).unreadCount()).toBe(4);

      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({ count: 4 });
    });

    it('is not asked for while the tab is hidden, and is asked for as soon as it is looked at again after a minute', async () => {
      await signedIn(2);
      visibility = 'hidden';

      vi.advanceTimersByTime(INBOX_POLL_MS * 3);
      http().expectNone(COUNT);

      visibility = 'visible';
      document.dispatchEvent(new Event('visibilitychange'));
      http().expectOne(COUNT).flush({ count: 5 });
      await settle();
      expect(TestBed.inject(InboxStore).unreadCount()).toBe(5);
    });

    it('is not asked for again at once when the tab is looked at again a moment after it asked', async () => {
      await signedIn(2);

      vi.advanceTimersByTime(5_000);
      document.dispatchEvent(new Event('visibilitychange'));

      http().expectNone(COUNT);
    });

    it('is not asked for twice at once', async () => {
      const store = await signedIn(2);

      void store.refreshCount();
      void store.refreshCount();

      http().expectOne(COUNT).flush({ count: 2 });
    });

    it('says nothing when it fails, keeps the number it had, and asks again at its time', async () => {
      const store = await signedIn(2);

      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({}, { status: 500, statusText: 'Server Error' });
      await settle();

      expect(store.unreadCount()).toBe(2);
      expect(store.error()).toBeNull();

      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({ count: 3 });
    });

    it('stops at sign-out, and forgets what it held', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1)], 2);

      ready.set(false);
      TestBed.tick();

      expect(store.unreadCount()).toBe(0);
      expect(store.items()).toEqual([]);
      vi.advanceTimersByTime(INBOX_POLL_MS * 2);
      http().expectNone(COUNT);
    });

    it('drops an answer that arrives after sign-out', async () => {
      const store = await signedIn(2);

      vi.advanceTimersByTime(INBOX_POLL_MS);
      const pending = http().expectOne(COUNT);
      ready.set(false);
      TestBed.tick();
      pending.flush({ count: 9 });
      await settle();

      expect(store.unreadCount()).toBe(0);
    });

    it('starts afresh when another person signs in', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1)], 2);

      ready.set(false);
      TestBed.tick();
      ready.set(true);
      TestBed.tick();
      http().expectOne(COUNT).flush({ count: 0 });
      await settle();

      expect(store.unreadCount()).toBe(0);
      expect(store.items()).toEqual([]);
    });
  });

  describe('the list', () => {
    it('is asked for 30 at a time, and held with the count the server gave with it', async () => {
      const store = await signedIn(2);

      await listed(store, [note(1), note(2, true)], 1);

      expect(store.items().map((item) => item.id)).toEqual([1, 2]);
      expect(store.unreadCount()).toBe(1);
      expect(store.error()).toBeNull();
      expect(store.loading()).toBe(false);
    });

    it('says it is loading while it is asked for', async () => {
      const store = await signedIn(2);

      const loading = store.load();
      expect(store.loading()).toBe(true);
      http().expectOne((request) => request.url === LIST).flush({ unreadCount: 0, items: [] });
      await loading;

      expect(store.loading()).toBe(false);
    });

    it('is asked for once when it is asked for twice at once', async () => {
      const store = await signedIn(2);

      const first = store.load();
      const second = store.load();
      http().expectOne((request) => request.url === LIST).flush({ unreadCount: 0, items: [] });

      await Promise.all([first, second]);
    });

    it('keeps what was loaded when asking again fails, and says why', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1)], 1);

      const loading = store.load();
      http().expectOne((request) => request.url === LIST).flush({ code: 'server_error', detail: 'The notifications could not be read.' }, { status: 500, statusText: 'Server Error' });
      await loading;

      expect(store.items().map((item) => item.id)).toEqual([1]);
      expect(store.error()).toEqual(expect.any(String));
      expect(store.loading()).toBe(false);
    });

    it('forgets the failure when it is asked for again and answers', async () => {
      const store = await signedIn(2);
      const failing = store.load();
      http().expectOne((request) => request.url === LIST).flush({}, { status: 500, statusText: 'Server Error' });
      await failing;
      expect(store.error()).not.toBeNull();

      await listed(store, [note(1)], 1);

      expect(store.error()).toBeNull();
    });

    it('is asked for again when the count changes under a list that was loaded', async () => {
      const store = await signedIn(1);
      await listed(store, [note(1)], 1);

      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({ count: 2 });
      await settle();

      expect(store.unreadCount()).toBe(2);
      http().expectOne((request) => request.url === LIST).flush({ unreadCount: 2, items: [note(3), note(1)] });
      await settle();
      expect(store.items().map((item) => item.id)).toEqual([3, 1]);
    });

    it('is not asked for when the count changes and it was never loaded, or when the count is the same', async () => {
      const store = await signedIn(1);
      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({ count: 2 });
      await settle();
      expect(store.unreadCount()).toBe(2);
      http().expectNone((request) => request.url === LIST);

      await listed(store, [note(1)], 2);
      vi.advanceTimersByTime(INBOX_POLL_MS);
      http().expectOne(COUNT).flush({ count: 2 });
      await settle();
      http().expectNone((request) => request.url === LIST);
    });
  });

  describe('reading', () => {
    it('marks one as read at once on the screen, takes it off the count, and tells the server', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1), note(2)], 2);

      const reading = store.markRead(1);

      expect(store.items().map((item) => item.isRead)).toEqual([true, false]);
      expect(store.unreadCount()).toBe(1);
      const request = http().expectOne(`${LIST}/1/read`);
      expect(request.request.method).toBe('POST');
      request.flush(null, { status: 204, statusText: 'No Content' });
      await reading;

      expect(store.unreadCount()).toBe(1);
    });

    it('does not take one that was read already off the count again', async () => {
      const store = await signedIn(1);
      await listed(store, [note(1, true), note(2)], 1);

      const reading = store.markRead(1);
      http().expectOne(`${LIST}/1/read`).flush(null, { status: 204, statusText: 'No Content' });
      await reading;

      expect(store.unreadCount()).toBe(1);
    });

    it('tells the server about one that is not in the list, and leaves the count where it is', async () => {
      const store = await signedIn(2);

      const reading = store.markRead(77);
      http().expectOne(`${LIST}/77/read`).flush(null, { status: 204, statusText: 'No Content' });
      await reading;

      expect(store.unreadCount()).toBe(2);
    });

    it('asks for the list again when the server did not take it, so the screen goes back to what is true', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1), note(2)], 2);

      const reading = store.markRead(1);
      http().expectOne(`${LIST}/1/read`).flush({ code: 'notification.not_found' }, { status: 404, statusText: 'Not Found' });
      await settle();

      // What the server says is true: the other one is still waiting, and the first is gone (somebody answered it).
      http().expectOne((request) => request.url === LIST).flush({ unreadCount: 1, items: [note(2)] });
      await reading;

      expect(store.items().map((item) => item.id)).toEqual([2]);
      expect(store.unreadCount()).toBe(1);
    });

    it('marks all as read at once, sets the count to nothing, and tells the server', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1), note(2), note(3, true)], 2);

      const reading = store.markAllRead();

      expect(store.items().every((item) => item.isRead)).toBe(true);
      expect(store.unreadCount()).toBe(0);
      const request = http().expectOne(`${LIST}/read-all`);
      expect(request.request.method).toBe('POST');
      request.flush(null, { status: 204, statusText: 'No Content' });
      await reading;
    });

    it('asks for the list again when the server did not take "all"', async () => {
      const store = await signedIn(2);
      await listed(store, [note(1), note(2)], 2);

      const reading = store.markAllRead();
      http().expectOne(`${LIST}/read-all`).flush({}, { status: 500, statusText: 'Server Error' });
      await settle();

      http().expectOne((request) => request.url === LIST).flush({ unreadCount: 2, items: [note(1), note(2)] });
      await reading;

      expect(store.items().map((item) => item.isRead)).toEqual([false, false]);
      expect(store.unreadCount()).toBe(2);
    });
  });
});
