import { DestroyRef, DOCUMENT, InjectionToken, Service, computed, inject, signal } from '@angular/core';
import {
  APPEARANCE_STORAGE_KEY,
  DEFAULT_APPEARANCE,
  DENSITY_ATTRIBUTE,
  EFFECTS_ATTRIBUTE,
  SEED_VARIABLE_NAMES,
  TEXT_SCALE_VALUES,
  TEXT_SCALE_VARIABLE,
  THEME_ATTRIBUTE,
  parseAppearance,
  normalizeSeed,
  seedVariables,
  serializeAppearance,
  type AppearanceSettings,
  type Density,
  type EffectsLevel,
  type ResolvedTheme,
  type TextScale,
  type ThemeMode,
} from './appearance';

/** Where the appearance is remembered between visits. The default is the browser's localStorage. */
export interface AppearanceStorage {
  read(): string | null;
  write(value: string): void;
  clear(): void;
}

/** localStorage, defensively: it can be missing, full or blocked (private browsing), and none of that may break the interface. */
function browserStorage(document: Document): AppearanceStorage {
  const storage = (): Storage | null => {
    try {
      return document.defaultView?.localStorage ?? null;
    } catch {
      return null;
    }
  };

  const guarded = <T>(action: (store: Storage) => T, fallback: T): T => {
    try {
      const store = storage();
      return store ? action(store) : fallback;
    } catch {
      return fallback;
    }
  };

  return {
    read: () => guarded((store) => store.getItem(APPEARANCE_STORAGE_KEY), null),
    write: (value) => guarded((store) => store.setItem(APPEARANCE_STORAGE_KEY, value), undefined),
    clear: () => guarded((store) => store.removeItem(APPEARANCE_STORAGE_KEY), undefined),
  };
}

export const APPEARANCE_STORAGE = new InjectionToken<AppearanceStorage>('APPEARANCE_STORAGE', {
  factory: () => browserStorage(inject(DOCUMENT)),
});

const DARK_QUERY = '(prefers-color-scheme: dark)';

/**
 * The theme engine: owns the appearance settings, applies them to the document and remembers them.
 *
 * It changes the look of the entire application by writing a few attributes and custom properties on <html>; every colour,
 * size and shadow is a token that already knows how to respond (see tokens/_tokens.scss). Components never talk to it: they
 * read tokens. Only the Settings screens and the shell (features and layout) inject it.
 *
 * What it does:
 *  - `data-theme` (light or dark), `data-density` and `data-effects` on <html>; `system` follows the operating system live;
 *  - for a chosen brand colour, the derived tones as `--erp-seed-primary-*`, guaranteed AA on both surfaces;
 *  - remembers the settings in the browser so the boot script can apply them before the first paint, and follows changes made
 *    in another tab.
 */
@Service()
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly storage = inject(APPEARANCE_STORAGE);
  private readonly state = signal<AppearanceSettings>(DEFAULT_APPEARANCE);
  private readonly systemPrefersDark = signal(false);

  /** The current settings. */
  readonly settings = this.state.asReadonly();
  readonly mode = computed(() => this.state().mode);
  readonly density = computed(() => this.state().density);
  readonly effects = computed(() => this.state().effects);
  readonly textScale = computed(() => this.state().textScale);
  /** The chosen brand colour as `#rrggbb`, or `null` for the built-in one. */
  readonly primarySeed = computed(() => this.state().seeds.primary);
  /** The theme actually shown: `system` resolved against the operating system. */
  readonly resolvedTheme = computed<ResolvedTheme>(() => {
    const mode = this.state().mode;
    return mode === 'system' ? (this.systemPrefersDark() ? 'dark' : 'light') : mode;
  });

  constructor() {
    this.state.set(this.restore());
    this.watchSystemTheme();
    this.watchOtherTabs();
    this.apply();
  }

  setMode(mode: ThemeMode): void {
    this.change({ ...this.state(), mode });
  }

  setDensity(density: Density): void {
    this.change({ ...this.state(), density });
  }

  /** How much depth, blur and translucency to use. The operating system's reduced-transparency and contrast requests still win. */
  setEffects(effects: EffectsLevel): void {
    this.change({ ...this.state(), effects });
  }

  /** How large the text is everywhere; the browser's own font size and zoom still apply on top. */
  setTextScale(textScale: TextScale): void {
    this.change({ ...this.state(), textScale });
  }

  /** Sets the brand colour; `null` goes back to the built-in one. Anything that is not a hex colour is ignored. */
  setPrimarySeed(seed: string | null): void {
    const primary = seed === null ? null : normalizeSeed(seed);
    if (seed !== null && primary === null) {
      return;
    }

    this.change({ ...this.state(), seeds: { ...this.state().seeds, primary } });
  }

  /** Applies a whole set of settings at once, as when a person's saved preferences arrive after they sign in. */
  replace(settings: AppearanceSettings): void {
    this.change(settings);
  }

  /** Back to the defaults, and forgets what was remembered. Called when someone signs out, so the next person starts clean. */
  reset(): void {
    this.state.set(DEFAULT_APPEARANCE);
    this.storage.clear();
    this.apply();
  }

  private change(next: AppearanceSettings): void {
    this.state.set(next);
    this.storage.write(serializeAppearance(next));
    this.apply();
  }

  private restore(): AppearanceSettings {
    const stored = this.storage.read();
    if (stored === null) {
      return DEFAULT_APPEARANCE;
    }

    try {
      return parseAppearance(JSON.parse(stored));
    } catch {
      return DEFAULT_APPEARANCE;
    }
  }

  /** Writes the state into the document. Idempotent: it is safe to call whenever anything may have changed. */
  private apply(): void {
    const root = this.document.documentElement;
    const settings = this.state();

    root.setAttribute(THEME_ATTRIBUTE, this.resolvedTheme());
    root.setAttribute(DENSITY_ATTRIBUTE, settings.density);
    root.setAttribute(EFFECTS_ATTRIBUTE, settings.effects);
    if (settings.textScale === 'default') {
      root.style.removeProperty(TEXT_SCALE_VARIABLE);
    } else {
      root.style.setProperty(TEXT_SCALE_VARIABLE, String(TEXT_SCALE_VALUES[settings.textScale]));
    }

    const variables = seedVariables(settings.seeds);
    for (const name of SEED_VARIABLE_NAMES) {
      const value = variables[name];
      if (value === undefined) {
        root.style.removeProperty(name);
      } else {
        root.style.setProperty(name, value);
      }
    }
  }

  private watchSystemTheme(): void {
    const query = this.document.defaultView?.matchMedia?.(DARK_QUERY);
    if (!query) {
      return;
    }

    this.systemPrefersDark.set(query.matches);
    const onChange = (event: MediaQueryListEvent) => {
      this.systemPrefersDark.set(event.matches);
      this.apply();
    };
    query.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
  }

  /** Another tab changed (or cleared) the settings: follow it, without writing back, which would only echo. */
  private watchOtherTabs(): void {
    const view = this.document.defaultView;
    if (!view) {
      return;
    }

    const onStorage = (event: StorageEvent) => {
      if (event.key !== APPEARANCE_STORAGE_KEY && event.key !== null) {
        return;
      }

      this.state.set(this.restore());
      this.apply();
    };
    view.addEventListener('storage', onStorage);
    inject(DestroyRef).onDestroy(() => view.removeEventListener('storage', onStorage));
  }
}
