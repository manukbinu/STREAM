import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Service, effect, inject, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { InboxItem } from '@erp/ui';
import { AuthService } from '../auth/auth-service';
import { ApiError } from '../http/api-error';
import { API_PREFIX } from '../http/api-paths';

/**
 * One thing the person was told, as `GET /api/v1/me/notifications` describes it. It is addressed to them or to a role they hold, and made for one company
 * (and maybe one branch of it): the working context they are in may be another, and `link` is where it leads (`/operations/rfqs?view=12`).
 */
export interface InboxNotification extends InboxItem {
  /** What it is about (`rfq.submitted`, ...): a stable code. */
  readonly kind: string;
  readonly body: string | null;
  /** An address inside the application, or nothing when it leads nowhere. */
  readonly link: string | null;
  readonly companyId: number;
  readonly branchId: number | null;
}

interface MyNotifications {
  readonly unreadCount: number;
  readonly items: readonly InboxNotification[];
}

interface UnreadCount {
  readonly count: number;
}

/** How many the panel asks for. */
const PANEL_SIZE = 30;

/** How often the bell asks how many have not been read, while the person is signed in and the tab is in view: often enough to be news, rarely enough to cost nothing. */
export const INBOX_POLL_MS = 60_000;

const BASE = `${API_PREFIX}/me/notifications`;

/**
 * What the signed-in person was told: how many they have not read (the number on the bell), and the newest of them (the panel). The server decides
 * what is theirs, from who they are and the roles they hold, across every company they work in: this never reads the working context.
 *
 *  - **The count** is asked for at sign-in and again every minute while the tab is in view (not at all in a tab that is hidden, and at once when it
 *    comes back after a minute or more). It says nothing when it fails: it asks again in a minute.
 *  - **The panel** is asked for when it opens (`load`), and again when the count changed under a list that was loaded, so it does not go stale. A
 *    failure is kept in `error`; what was loaded stays.
 *  - **Reading** marks one (`markRead`) or all (`markAllRead`) as read at once on the screen and tells the server; if the server did not take it
 *    (somebody else answered the notification meanwhile), the list is asked for again, so the screen goes back to what is true.
 *
 * Everything is forgotten at sign-out, and an answer that arrives after it is dropped.
 */
@Service()
export class InboxStore {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);

  private readonly itemState = signal<readonly InboxNotification[]>([]);
  private readonly unreadState = signal(0);
  private readonly loadingState = signal(false);
  private readonly errorState = signal<string | null>(null);

  /** The newest notifications, as of the last `load`, and what the person has done to them since. */
  readonly items = this.itemState.asReadonly();
  /** How many the person has not read: it can be more than `items` holds. */
  readonly unreadCount = this.unreadState.asReadonly();
  /** The list is being asked for. */
  readonly loading = this.loadingState.asReadonly();
  /** Why the list could not be had, in a sentence for a person. */
  readonly error = this.errorState.asReadonly();

  /** Changes at sign-out: an answer on its way then belongs to the person who has gone. */
  private generation = 0;
  private listing: Promise<void> | null = null;
  private counting: Promise<void> | null = null;
  private listed = false;
  private countedAt = 0;

  constructor() {
    effect((onCleanup) => {
      if (!this.auth.isReady()) {
        untracked(() => this.clear());
        return;
      }

      untracked(() => void this.refreshCount());
      const timer = setInterval(() => {
        if (this.inView()) {
          void this.refreshCount();
        }
      }, INBOX_POLL_MS);
      // A tab that was hidden has not asked: it does, as soon as it is looked at again, unless it asked a moment ago.
      const resume = () => {
        if (this.inView() && Date.now() - this.countedAt >= INBOX_POLL_MS) {
          void this.refreshCount();
        }
      };
      this.document.addEventListener('visibilitychange', resume);
      onCleanup(() => {
        clearInterval(timer);
        this.document.removeEventListener('visibilitychange', resume);
      });
    });
  }

  /** Asks for the newest notifications and how many are unread. Calls made while one is on its way share it. */
  load(): Promise<void> {
    const run: Promise<void> = (this.listing ??= this.fetchList().finally(() => {
      if (this.listing === run) {
        this.listing = null;
      }
    }));
    return run;
  }

  /** Asks how many have not been read. Never fails: a poll that does not get an answer asks again at its time. */
  refreshCount(): Promise<void> {
    const run: Promise<void> = (this.counting ??= this.fetchCount().finally(() => {
      if (this.counting === run) {
        this.counting = null;
      }
    }));
    return run;
  }

  /** The person read one: it is read on the screen at once, and the server is told. */
  async markRead(id: number): Promise<void> {
    const generation = this.generation;
    const item = this.itemState().find((candidate) => candidate.id === id);
    if (item !== undefined && !item.isRead) {
      this.itemState.update((items) => items.map((candidate) => (candidate.id === id ? { ...candidate, isRead: true } : candidate)));
      this.unreadState.update((count) => Math.max(0, count - 1));
    }

    try {
      await firstValueFrom(this.http.post<void>(`${BASE}/${id}/read`, null));
    } catch {
      // The server did not take it (it was answered meanwhile, or the call failed): the screen goes back to what is true.
      if (generation === this.generation) {
        await this.load();
      }
    }
  }

  /** The person read them all: they are read on the screen at once, and the server is told. */
  async markAllRead(): Promise<void> {
    const generation = this.generation;
    this.itemState.update((items) => items.map((candidate) => (candidate.isRead ? candidate : { ...candidate, isRead: true })));
    this.unreadState.set(0);

    try {
      await firstValueFrom(this.http.post<void>(`${BASE}/read-all`, null));
    } catch {
      if (generation === this.generation) {
        await this.load();
      }
    }
  }

  /** Forgets everything: sign-out, or another person signing in. */
  clear(): void {
    this.generation++;
    this.listing = null;
    this.counting = null;
    this.listed = false;
    this.countedAt = 0;
    this.itemState.set([]);
    this.unreadState.set(0);
    this.loadingState.set(false);
    this.errorState.set(null);
  }

  /** The tab is where the person looks (or the browser cannot say): a hidden one does not ask. */
  private inView(): boolean {
    return this.document.visibilityState !== 'hidden';
  }

  private async fetchList(): Promise<void> {
    const generation = this.generation;
    this.loadingState.set(true);
    try {
      const body = await firstValueFrom(this.http.get<MyNotifications>(BASE, { params: { take: PANEL_SIZE } }));
      if (generation === this.generation) {
        this.itemState.set(body.items);
        this.unreadState.set(body.unreadCount);
        this.errorState.set(null);
        this.listed = true;
      }
    } catch (error) {
      if (generation === this.generation) {
        this.errorState.set(ApiError.from(error).message);
      }
    } finally {
      if (generation === this.generation) {
        this.loadingState.set(false);
      }
    }
  }

  private async fetchCount(): Promise<void> {
    const generation = this.generation;
    try {
      const { count } = await firstValueFrom(this.http.get<UnreadCount>(`${BASE}/unread-count`));
      if (generation !== this.generation) {
        return;
      }

      this.countedAt = Date.now();
      const changed = count !== this.unreadState();
      this.unreadState.set(count);
      // A list that was loaded does not hold what the number now says.
      if (changed && this.listed) {
        void this.load();
      }
    } catch {
      // Nothing is said: the bell keeps the number it had, and asks again at its time.
    }
  }
}
