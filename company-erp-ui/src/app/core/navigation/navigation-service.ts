import { HttpClient } from '@angular/common/http';
import { Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth-service';
import { API_PREFIX } from '../http/api-paths';

export type NavigationKind = 'module' | 'section' | 'menu' | 'page';

/** One entry of the menu, as `GET /api/v1/me/navigation` describes it. The server already left out whatever the person may not see. */
export interface NavigationNode {
  readonly code: string;
  readonly name: string;
  readonly kind: NavigationKind;
  readonly icon: string | null;
  readonly route: string | null;
  readonly items: readonly NavigationNode[];
}

export interface NavigationResponse {
  readonly version: number;
  readonly modules: readonly NavigationNode[];
}

export type NavigationStatus = 'idle' | 'loading' | 'ready' | 'error';

const MIN_RELOAD_INTERVAL_MS = 1_000;

/** The route of an entry without its query string and fragment. */
const pathOnly = (url: string): string => url.split(/[?#]/, 1)[0];

/**
 * The main menu of the signed-in person: modules, then Settings (the server orders them), built by the server from what they may view.
 * It is loaded after sign-in, cleared at sign-out, and fetched again when a response carries a newer `X-Authz-Version`.
 * Logout is not part of it: the shell appends that.
 */
@Service()
export class NavigationService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  private readonly state = signal<{ readonly status: NavigationStatus; readonly modules: readonly NavigationNode[]; readonly version: number }>({
    status: 'idle',
    modules: [],
    version: 0,
  });
  private loading: Promise<void> | null = null;
  private loadedAt = 0;

  readonly status = computed(() => this.state().status);
  readonly modules = computed(() => this.state().modules);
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

  load(): Promise<void> {
    this.loading ??= this.fetch().finally(() => {
      this.loading = null;
    });
    return this.loading;
  }

  observe(version: number): void {
    const { status, version: held } = this.state();
    if (status === 'ready' && version > held && this.loading === null && Date.now() - this.loadedAt >= MIN_RELOAD_INTERVAL_MS) {
      void this.load();
    }
  }

  clear(): void {
    this.state.set({ status: 'idle', modules: [], version: 0 });
  }

  /**
   * The entries leading to the one whose route is `url`, outermost first (module, section, menu, page); empty when the menu has no
   * such entry. For breadcrumbs and the page title. The query string is ignored: records open as modals over their list.
   */
  trail(url: string): readonly NavigationNode[] {
    const path = pathOnly(url);
    const walk = (nodes: readonly NavigationNode[], ancestors: readonly NavigationNode[]): readonly NavigationNode[] | null => {
      for (const node of nodes) {
        const here = [...ancestors, node];
        if (node.route !== null && pathOnly(node.route) === path) {
          return here;
        }
        const found = walk(node.items, here);
        if (found) {
          return found;
        }
      }
      return null;
    };

    return walk(this.modules(), []) ?? [];
  }

  private async fetch(): Promise<void> {
    this.state.update((current) => ({ ...current, status: current.status === 'ready' ? 'ready' : 'loading' }));
    try {
      const body = await firstValueFrom(this.http.get<NavigationResponse>(`${API_PREFIX}/me/navigation`));
      if (this.auth.isReady()) {
        this.state.set({ status: 'ready', modules: body.modules, version: body.version });
        this.loadedAt = Date.now();
      }
    } catch {
      this.state.update((current) => ({ ...current, status: current.status === 'ready' ? 'ready' : 'error' }));
    }
  }
}
