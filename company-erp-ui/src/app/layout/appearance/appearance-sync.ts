import { Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { ApiError, AuthService, PREFERENCE_KEYS, PreferencesService, type AppearanceState, type PreferenceKey, type PreferenceValues } from '@erp/core';
import { ThemeService, sameAppearance, type AppearanceSettings } from '@erp/theme';
import {
  appearanceFromPreferences,
  baseOf,
  effectivePreferences,
  ownChoices,
  patchOf,
  preferencesFromAppearance,
  withPreference,
  type AppearanceLayers,
} from './appearance-preferences';

export type AppearanceSaveResult = { readonly ok: true } | { readonly ok: false; readonly error: ApiError };

/** What the server said about the person's appearance, as the page keeps it. */
interface Loaded extends AppearanceLayers {
  /** What applies to the person, as the server resolved it (and as this page works it out after a save). */
  readonly values: PreferenceValues;
}

const NO_LAYERS: AppearanceLayers = { defaults: {}, locked: new Set(), own: {} };

const NOT_LOADED = new ApiError(0, 'appearance.not_loaded', 'Your saved settings could not be loaded, so nothing can be saved now. Reload the page and try again.');
const LOADED_JUST_NOW = new ApiError(0, 'appearance.loaded_just_now', 'Your saved settings had not loaded yet. They have now, and the page shows them: make your change again, then save.');

/**
 * Keeps the interface's appearance and what the server says about it together.
 *
 *  - After sign-in the appearance is fetched (`GET settings/appearance`): the organization's defaults, the settings it has locked and the person's own
 *    choices, and what applies is put on screen. Until then the browser's own copy (written by the theme engine, applied before the first paint) is shown.
 *  - The Settings screens change the theme live, as a preview (`preview`), and call `save` to keep it; `revert` throws the preview away and `reset` forgets
 *    the person's choices for some settings. What is "saved" here is what the server holds.
 *  - A setting the organization has locked is the organization's and cannot be previewed, and is never sent: the server refuses a choice for one.
 *  - At sign-out the appearance goes back to the defaults and the browser forgets it, so the next person at a shared computer starts clean.
 *
 * It is created when the application starts (`provideLayout`), so it is listening on every page, the sign-in page included.
 */
@Service()
export class AppearanceSync {
  private readonly auth = inject(AuthService);
  private readonly preferences = inject(PreferencesService);
  private readonly theme = inject(ThemeService);

  private readonly loaded = signal<Loaded | null>(null);
  private session = 0;

  /** What the server holds of the person's own choices, or null until it has answered. */
  readonly saved = computed(() => this.loaded()?.own ?? null);
  /** What the organization set as the default of a setting. */
  readonly defaults = computed<PreferenceValues>(() => this.loaded()?.defaults ?? {});
  /** The settings the organization has locked. */
  readonly locked = computed<ReadonlySet<PreferenceKey>>(() => this.loaded()?.locked ?? NO_LAYERS.locked);
  /** The appearance on screen now, as settings: what the controls of a screen show. */
  readonly current = computed<PreferenceValues>(() => preferencesFromAppearance(this.theme.settings()));
  /** The appearance that applies to the person, as the server holds it (the defaults where there are none). */
  readonly savedAppearance = computed<AppearanceSettings>(() => appearanceFromPreferences(this.loaded()?.values ?? {}));
  /** The appearance on screen now differs from what is saved: a preview not yet kept. */
  readonly hasUnsavedChanges = computed(() => this.loaded() !== null && !sameAppearance(this.theme.settings(), this.savedAppearance()));

  constructor() {
    effect(() => {
      if (this.auth.isReady()) {
        untracked(() => void this.pull(++this.session));
      } else {
        untracked(() => this.forget());
      }
    });
  }

  /** Whether the organization has locked a setting: the person cannot change it, and the screens show it switched off. */
  isLocked(key: PreferenceKey): boolean {
    return this.locked().has(key);
  }

  /** What a setting is when the person chooses nothing of their own: the organization's default, else the application's (for a colour, none). */
  base(key: PreferenceKey): string | null {
    return baseOf(key, this.defaults()) ?? null;
  }

  /** Previews one setting (`null` for a colour: none chosen). Nothing is kept until `save`; a locked setting cannot be changed. */
  preview(key: PreferenceKey, value: string | null): void {
    this.previewMany({ [key]: value });
  }

  /** Previews several settings at once, as one change (a theme is a few of them): the colours are judged together, not one after the other. A locked setting is left as it is. */
  previewMany(changes: Readonly<Partial<Record<PreferenceKey, string | null>>>): void {
    let next = this.theme.settings();
    for (const [key, value] of Object.entries(changes) as [PreferenceKey, string | null | undefined][]) {
      if (value !== undefined && !this.isLocked(key)) {
        next = withPreference(next, key, value);
      }
    }
    this.theme.patch(patchOf(next));
  }

  /**
   * Keeps what is on screen: saves the person's own choices (the server replaces the whole set) and remembers what the server stored. Only what the
   * person changed becomes a choice of their own (`ownChoices`); colours that cannot be read are never kept (the theme engine's contrast guard): the call is
   * refused, with the reason, and nothing is sent.
   */
  async save(): Promise<AppearanceSaveResult> {
    const unreadable = this.theme.issues()[0];
    if (unreadable !== undefined) {
      return { ok: false, error: new ApiError(400, 'appearance.unreadable', `${unreadable.summary} Choose colours that can be read before saving.`) };
    }

    // The server replaces the whole set, so what the person had must be known: else a save would take their other choices away. If it was never
    // heard it is asked for again, and shown: what is on screen came from the browser's copy, so a change cannot be told from what was just not loaded.
    const loaded = this.loaded();
    if (loaded === null) {
      await this.pull(this.session);
      return { ok: false, error: this.loaded() === null ? NOT_LOADED : LOADED_JUST_NOW };
    }

    const choices = ownChoices({ now: this.theme.settings(), saved: this.savedAppearance(), layers: loaded });
    return this.store(choices);
  }

  /**
   * Forgets the person's own choices for some settings, so that what the organization says (or the application's own default) applies to them again,
   * and shows it. It always works on what is on screen, whatever the colours are: only the settings it names change, and the rest of the person's choices are kept.
   */
  async reset(keys: readonly PreferenceKey[]): Promise<AppearanceSaveResult> {
    const loaded = this.loaded() ?? (await this.load());
    if (loaded === null) {
      return { ok: false, error: NOT_LOADED };
    }

    const forgotten = new Set<PreferenceKey>([...keys, ...loaded.locked]);
    const remaining: Partial<Record<PreferenceKey, string>> = {};
    for (const key of PREFERENCE_KEYS) {
      const value = loaded.own[key];
      if (value !== undefined && !forgotten.has(key)) {
        remaining[key] = value;
      }
    }

    // Nothing of theirs to forget on this page (it is already what applies): only the preview goes back.
    if (keys.every((key) => loaded.own[key] === undefined)) {
      this.revert();
      return { ok: true };
    }
    return this.store(remaining);
  }

  /**
   * Asks the server again what applies to the person and shows it: the organization's defaults and locks may have changed (the person is the one who
   * changed them, on the organization's screen). A preview that was not saved is replaced by it.
   */
  async refresh(): Promise<void> {
    await this.pull(this.session);
  }

  /** Throws away a preview that was not saved: back to what the server shows the person. */
  revert(): void {
    this.theme.replace(this.savedAppearance());
  }

  private async store(choices: PreferenceValues): Promise<AppearanceSaveResult> {
    const session = this.session;
    const result = await this.preferences.trySave(choices);
    // The person signed out while it was being saved: whatever came of it is not for the next person's screen.
    if (session !== this.session) {
      return result.ok ? { ok: true } : { ok: false, error: result.error };
    }

    if (result.ok) {
      this.keep(result.values);
      return { ok: true };
    }

    // The organization locked something since the page was opened: what applies now is shown, and the person is told why nothing was kept.
    if (result.error.code === 'settings.locked') {
      await this.pull(this.session);
      return {
        ok: false,
        error: new ApiError(
          result.error.status,
          result.error.code,
          'Your organization has just set one of these settings, so it could not be changed. What applies now is shown.',
          result.error.fieldErrors,
          result.error.correlationId,
        ),
      };
    }
    return { ok: false, error: result.error };
  }

  /** The server holds these choices: what applies is worked out from them, and is what is on screen. */
  private keep(own: PreferenceValues): void {
    const layers = this.loaded() ?? NO_LAYERS;
    const values = effectivePreferences({ ...layers, own });
    this.loaded.set({ ...layers, own, values });
    this.theme.replace(appearanceFromPreferences(values));
  }

  /** Asks the server for what it holds, when it was never heard. */
  private async load(): Promise<Loaded | null> {
    if (this.auth.isReady()) {
      await this.pull(this.session);
    }
    return this.loaded();
  }

  /** Asks the server, and shows what it says if the person who asked is still the one who is signed in (a sign-out, or another sign-in, ends a session). */
  private async pull(session: number): Promise<void> {
    try {
      const state = await this.preferences.loadAppearance();
      if (session === this.session && this.auth.isReady()) {
        this.adopt(state);
      }
    } catch {
      // The appearance is a convenience: without it the browser's own copy stays on screen and the application works.
    }
  }

  private adopt(state: AppearanceState): void {
    this.loaded.set({ defaults: state.defaults, locked: new Set(state.locked), own: state.own, values: state.values });
    this.theme.setDefaults(Object.keys(state.defaults).length > 0 ? appearanceFromPreferences(state.defaults) : null);
    this.theme.replace(appearanceFromPreferences(state.values));
  }

  private forget(): void {
    this.session++;
    if (this.loaded() !== null) {
      this.loaded.set(null);
      this.theme.reset();
    }
  }
}
