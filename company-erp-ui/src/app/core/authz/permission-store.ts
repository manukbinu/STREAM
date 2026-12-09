import { HttpClient } from '@angular/common/http';
import { Service, computed, effect, inject, signal, untracked } from '@angular/core';
import type { PermissionChecker } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { API_PREFIX } from '../http/api-paths';

/** `GET /api/v1/me/permissions`. */
export interface MyPermissions {
  readonly version: number;
  readonly permissions: readonly string[];
}

export type PermissionStatus = 'idle' | 'loading' | 'ready' | 'error';

/** The least time between two reloads prompted by a newer version, so a burst of responses fetches once. */
const MIN_RELOAD_INTERVAL_MS = 1_000;

/**
 * What the signed-in person may do, as the server computed it: the flat codes of every permission they hold, and the version of that set.
 * Buttons, menus and routes ask `can(code)`; they are convenience only, because the API refuses what the person may not do whatever the
 * page shows.
 *
 * `can` reads signals, so a component that asks it re-renders when the permissions change: loaded after sign-in, cleared at sign-out, and
 * fetched again when a response carries a newer `X-Authz-Version` (an administrator changed a role while the person was working).
 */
@Service()
export class PermissionStore implements PermissionChecker {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  private readonly state = signal<{ readonly status: PermissionStatus; readonly codes: ReadonlySet<string>; readonly version: number }>({
    status: 'idle',
    codes: new Set(),
    version: 0,
  });
  private loading: Promise<void> | null = null;
  private loadedAt = 0;

  readonly status = computed(() => this.state().status);
  /** The version of the permissions held now (0 before they are loaded). */
  readonly version = computed(() => this.state().version);

  constructor() {
    effect(() => {
      if (this.auth.isReady()) {
        untracked(() => void this.load());
      } else {
        untracked(() => this.clear());
      }
    });
  }

  can(permission: string): boolean {
    return this.state().codes.has(permission);
  }

  canAny(permissions: readonly string[]): boolean {
    return permissions.some((permission) => this.can(permission));
  }

  /** Fetches the permissions; calls made while one is in flight share it. */
  load(): Promise<void> {
    this.loading ??= this.fetch().finally(() => {
      this.loading = null;
    });
    return this.loading;
  }

  /** Resolves once the permissions are known (or known to be unavailable). For guards, which must not decide on an empty set. */
  async ensureLoaded(): Promise<void> {
    if (this.state().status !== 'ready') {
      await this.load();
    }
  }

  /** Called with the version a response carried: fetches again if it is newer than what is held. */
  observe(version: number): void {
    const { status, version: held } = this.state();
    if (status === 'ready' && version > held && this.loading === null && Date.now() - this.loadedAt >= MIN_RELOAD_INTERVAL_MS) {
      void this.load();
    }
  }

  clear(): void {
    this.state.set({ status: 'idle', codes: new Set(), version: 0 });
  }

  private async fetch(): Promise<void> {
    this.state.update((current) => ({ ...current, status: current.status === 'ready' ? 'ready' : 'loading' }));
    try {
      const body = await firstValueFrom(this.http.get<MyPermissions>(`${API_PREFIX}/me/permissions`));
      // A sign-out while the call was in flight must not leave the next person with the last one's permissions.
      if (this.auth.isReady()) {
        this.state.set({ status: 'ready', codes: new Set(body.permissions), version: body.version });
        this.loadedAt = Date.now();
      }
    } catch {
      this.state.update((current) => ({ ...current, status: current.status === 'ready' ? 'ready' : 'error' }));
    }
  }
}
