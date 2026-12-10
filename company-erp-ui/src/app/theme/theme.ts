import { DestroyRef, DOCUMENT, InjectionToken, Service, computed, inject, signal } from '@angular/core';
import {
  APPEARANCE_STORAGE_KEY,
  DEFAULT_APPEARANCE,
  FONT_FACES,
  SEED_VARIABLE_NAMES,
  TEXT_SCALE_VALUES,
  TEXT_SCALE_VARIABLE,
  THEME_ATTRIBUTE,
  choiceAttributes,
  normalizeSeed,
  parseAppearance,
  patchAppearance,
  seedVariables,
  serializeAppearance,
  themeOf,
  type AppearancePatch,
  type AppearanceSettings,
  type Density,
  type DepthLevel,
  type EffectsLevel,
  type FontFamily,
  type FontWeight,
  type ResolvedTheme,
  type TextScale,
  type ThemeMode,
} from './appearance';
import { checkAppearance, safeFallback, type ContrastIssue } from './contrast';
import { SEED_ROLES, familyOf, type SeedRole } from './palette';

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

/** The part of the settings that is colour: what the contrast guard judges, and what it keeps as it was when it refuses a change. */
interface Colours {
  readonly mode: ThemeMode;
  readonly seeds: AppearanceSettings['seeds'];
}

const coloursOf = (settings: AppearanceSettings): Colours => ({ mode: settings.mode, seeds: settings.seeds });

/**
 * The theme engine: owns the appearance settings, applies them to the document and remembers them.
 *
 * It changes the look of the entire application by writing a few attributes and custom properties on <html>; every colour, size and shadow
 * is a token that already knows how to respond (see tokens/_semantic.scss and tokens/_options.scss). Components never talk to it: they read
 * tokens. Only the Settings screens and the shell (features and layout) inject it.
 *
 * What it does:
 *  - `data-theme` (light or dark) and one attribute for every other choice (`data-density`, `data-effects`, `data-depth`, `data-font`,
 *    `data-weight`, `data-radius`, `data-icon-size`, `data-content-width`, `data-card-style`, `data-button-style`, `data-table-style`,
 *    `data-field-style`, `data-navbar-*`, `data-sidebar-*`) on <html>; `system` follows the operating system live;
 *  - for the colours a person chose (primary, secondary, accent, background, text), the tones derived from them as `--erp-seed-*` custom
 *    properties, readable by construction (see palette.ts); a font family that is not the system's has its files loaded the first time it is
 *    shown, and not before;
 *  - the contrast guard: a combination of colours that cannot be read is **never applied**. `settings()` is what was asked for, `applied()` is
 *    what is on the page, and `issues()` says why they differ. A change that would make the interface unreadable leaves the page as it was
 *    (the colours that last passed), and the Settings screens show the failure;
 *  - remembers what is on the page in the browser so the boot script can apply it before the first paint, and follows changes made in another tab;
 *  - `resetAll()` always works: it goes back to the organization's defaults (or the built-in ones), whatever state the settings are in.
 */
@Service()
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly storage = inject(APPEARANCE_STORAGE);
  /** What was asked for. */
  private readonly asked = signal<AppearanceSettings>(DEFAULT_APPEARANCE);
  /** What is on the page: what was asked for, with the colours of the last combination that read where the asked-for ones do not. */
  private readonly shown = signal<AppearanceSettings>(DEFAULT_APPEARANCE);
  private readonly found = signal<readonly ContrastIssue[]>([]);
  private readonly organization = signal<AppearanceSettings | null>(null);
  private readonly systemPrefersDark = signal(false);
  private readonly fonts = new Set<FontFamily>();
  /** The last colours that read. */
  private lastSafe: Colours = coloursOf(DEFAULT_APPEARANCE);

  /** The current settings, as asked for: what a Settings screen shows. Saved only when `issues()` is empty. */
  readonly settings = this.asked.asReadonly();
  /** The settings on the page: the same, except that colours that do not read are the last ones that did. */
  readonly applied = this.shown.asReadonly();
  /** The pairs of colours the asked-for settings cannot read, with their ratios and what to do. Empty when the combination reads. */
  readonly issues = this.found.asReadonly();
  /** Whether what was asked for may be kept: it is on the page as it is. */
  readonly canSave = computed(() => this.found().length === 0);
  /** What an organization default says for every setting, when the organization has set any: what `resetAll()` goes back to. */
  readonly defaults = this.organization.asReadonly();

  readonly mode = computed(() => this.asked().mode);
  readonly density = computed(() => this.asked().density);
  readonly effects = computed(() => this.asked().effects);
  readonly depth = computed(() => this.asked().depth);
  readonly textScale = computed(() => this.asked().textScale);
  readonly fontFamily = computed(() => this.asked().fontFamily);
  readonly fontWeight = computed(() => this.asked().fontWeight);
  /** The colours chosen, as `#rrggbb`; `null` keeps the built-in one. */
  readonly seeds = computed(() => this.asked().seeds);
  /** The chosen brand colour as `#rrggbb`, or `null` for the built-in one. */
  readonly primarySeed = computed(() => this.asked().seeds.primary);

  /** The layout options of what is on the page: the content width, the corners, and the styles of cards, buttons, tables, icons and fields. */
  readonly layout = computed(() => this.shown().layout);
  /** The options of the top bar, of what is on the page. The shell reads these; it never reads storage. */
  readonly navbar = computed(() => this.shown().navbar);
  /** The options of the sidebar, of what is on the page. */
  readonly sidebar = computed(() => this.shown().sidebar);

  /** The theme actually shown: `system` resolved against the operating system, and a page background of the person's own deciding for itself. */
  readonly resolvedTheme = computed<ResolvedTheme>(() => themeOf(this.shown(), this.systemPrefersDark()));
  /** The page has a background of the person's own, so it is light or dark by that colour and not by the mode. */
  readonly followsBackground = computed(() => familyOf(this.shown().seeds) !== null);

  constructor() {
    this.watchSystemTheme();
    const restored = this.restore();
    this.asked.set(restored);
    this.shown.set(restored);
    this.lastSafe = coloursOf(restored);
    this.watchOtherTabs();
    this.apply();
  }

  setMode(mode: ThemeMode): void {
    this.patch({ mode });
  }

  setDensity(density: Density): void {
    this.patch({ density });
  }

  /** How much depth, blur and translucency to use. The operating system's reduced-transparency and contrast requests still win. */
  setEffects(effects: EffectsLevel): void {
    this.patch({ effects });
  }

  /** How deep the neumorphic shadows are, whatever the effects level (which can still take them away). */
  setDepth(depth: DepthLevel): void {
    this.patch({ depth });
  }

  /** How large the text is everywhere; the browser's own font size and zoom still apply on top. */
  setTextScale(textScale: TextScale): void {
    this.patch({ textScale });
  }

  /** The font of the interface. A bundled family's files are loaded the first time it is shown. */
  setFontFamily(fontFamily: FontFamily): void {
    this.patch({ fontFamily });
  }

  setFontWeight(fontWeight: FontWeight): void {
    this.patch({ fontWeight });
  }

  /** Sets the brand colour; `null` goes back to the built-in one. Anything that is not a hex colour is ignored. */
  setPrimarySeed(seed: string | null): void {
    this.setSeed('primary', seed);
  }

  /** Sets one of the five colours; `null` goes back to the built-in one. Anything that is not a hex colour is ignored. */
  setSeed(role: SeedRole, seed: string | null): void {
    this.patch({ seeds: { [role]: seed } });
  }

  /**
   * Changes some of the settings, each group in part: `patch({ navbar: { height: 'tall' }, seeds: { text: '#222222' } })`. A colour that is not a
   * hex colour is ignored. The change is a preview: if its colours cannot be read, the page keeps the colours that last could, and `issues()` says why.
   */
  patch(patch: AppearancePatch): void {
    let seeds: Partial<Record<SeedRole, string | null>> | undefined;
    if (patch.seeds !== undefined) {
      seeds = {};
      for (const role of SEED_ROLES) {
        const value = patch.seeds[role];
        if (value === undefined) {
          continue;
        }

        const seed = value === null ? null : normalizeSeed(value);
        if (value !== null && seed === null) {
          return; // not a colour: nothing changes
        }
        seeds[role] = seed;
      }
    }

    this.change(patchAppearance(this.asked(), { ...patch, seeds }), false);
  }

  /**
   * Applies a whole set of settings at once, as when a person's saved preferences arrive after they sign in. Colours that cannot be read are
   * not applied: the colours of the built-in theme are, until the person chooses others, and `issues()` says why.
   */
  replace(settings: AppearanceSettings): void {
    this.change(settings, true);
  }

  /** What the organization says the settings are when a person has chosen nothing: `resetAll()` goes back to it. `null` for no organization defaults. */
  setDefaults(settings: AppearanceSettings | null): void {
    this.organization.set(settings);
  }

  /**
   * Every setting back to the organization's default, or the built-in one where it has none. It always works: it does not depend on what the settings
   * are now, readable or not, nor on what was stored.
   */
  resetAll(): void {
    this.change(this.organization() ?? DEFAULT_APPEARANCE, true);
  }

  /** Back to the built-in settings, and forgets what was remembered, and the organization's defaults. Called when someone signs out, so the next person starts clean. */
  reset(): void {
    this.organization.set(null);
    this.asked.set(DEFAULT_APPEARANCE);
    this.shown.set(DEFAULT_APPEARANCE);
    this.found.set([]);
    this.lastSafe = coloursOf(DEFAULT_APPEARANCE);
    this.storage.clear();
    this.apply();
  }

  /** Brings a family's files in if they are not there yet. For the engine itself, and for a screen that shows a family's name in its own face. */
  loadFont(family: FontFamily): void {
    const stylesheet = FONT_FACES[family].stylesheet;
    if (stylesheet === null || this.fonts.has(family)) {
      return;
    }

    this.fonts.add(family);
    const link = this.document.createElement('link');
    link.rel = 'stylesheet';
    link.href = stylesheet;
    link.setAttribute('data-erp-font', family);
    // A family that could not be fetched (offline) is tried again the next time it is asked for; the system font is shown meanwhile.
    link.addEventListener('error', () => {
      link.remove();
      this.fonts.delete(family);
    });
    this.document.head.appendChild(link);
  }

  /**
   * Takes new settings. What is asked for is always kept (`settings()`); what reaches the page depends on whether its colours read. A change (an edit
   * on a Settings screen) that does not leaves the page as it was; a load (the person's saved settings, a reset) that does not puts the built-in colours
   * in place of the ones that do not read, so a page never opens unreadable.
   */
  private change(next: AppearanceSettings, load: boolean): void {
    const issues = checkAppearance(next);
    let painted: AppearanceSettings;
    if (issues.length === 0) {
      painted = next;
    } else if (load) {
      painted = safeFallback(next);
    } else {
      painted = { ...next, ...this.lastSafe };
    }

    this.asked.set(next);
    this.found.set(issues);
    this.shown.set(painted);
    this.lastSafe = issues.length === 0 || load ? coloursOf(painted) : this.lastSafe;
    this.storage.write(serializeAppearance(painted));
    this.apply();
  }

  /** What the browser remembered, or the built-in settings: whatever it holds, what comes out reads (a combination that does not is put right). */
  private restore(): AppearanceSettings {
    const stored = this.storage.read();
    if (stored === null) {
      return DEFAULT_APPEARANCE;
    }

    try {
      return safeFallback(parseAppearance(JSON.parse(stored)));
    } catch {
      return DEFAULT_APPEARANCE;
    }
  }

  /** Writes what is on the page into the document. Idempotent: it is safe to call whenever anything may have changed. */
  private apply(): void {
    const root = this.document.documentElement;
    const settings = this.shown();

    root.setAttribute(THEME_ATTRIBUTE, this.resolvedTheme());
    for (const [name, value] of Object.entries(choiceAttributes(settings))) {
      root.setAttribute(name, value);
    }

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

    this.loadFont(settings.fontFamily);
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

      const restored = this.restore();
      this.asked.set(restored);
      this.shown.set(restored);
      this.found.set([]);
      this.lastSafe = coloursOf(restored);
      this.apply();
    };
    view.addEventListener('storage', onStorage);
    inject(DestroyRef).onDestroy(() => view.removeEventListener('storage', onStorage));
  }
}
