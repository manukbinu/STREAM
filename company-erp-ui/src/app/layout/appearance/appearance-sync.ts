import { Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { ApiError, AuthService, PreferencesService, type PreferenceValues } from '@erp/core';
import { DEFAULT_APPEARANCE, ThemeService, type AppearanceSettings } from '@erp/theme';
import { appearanceFromPreferences, preferencesFromAppearance } from './appearance-preferences';

export type AppearanceSaveResult = { readonly ok: true } | { readonly ok: false; readonly error: ApiError };

/**
 * Keeps the interface's appearance and the signed-in person's saved preferences together.
 *
 *  - After sign-in the person's preferences are fetched and applied, so their theme, brand colour and text size follow them to any
 *    device. Until then the browser's own copy (written by the theme engine, applied before the first paint) is what is shown.
 *  - The Settings screens change the theme live, as a preview, and call `save` to keep it; `revert` throws the preview away. What is
 *    "saved" here is what the server holds.
 *  - At sign-out the appearance goes back to the defaults and the browser forgets it, so the next person at a shared computer starts
 *    clean.
 *
 * It is created when the application starts (`provideLayout`), so it is listening on every page, the sign-in page included.
 */
@Service()
export class AppearanceSync {
  private readonly auth = inject(AuthService);
  private readonly preferences = inject(PreferencesService);
  private readonly theme = inject(ThemeService);

  private readonly savedState = signal<PreferenceValues | null>(null);
  private session = 0;

  /** What the server holds for the person, or null until it has answered. */
  readonly saved = this.savedState.asReadonly();
  /** The appearance the saved preferences describe (the defaults where there are none). */
  readonly savedAppearance = computed<AppearanceSettings>(() => appearanceFromPreferences(this.savedState() ?? {}));
  /** The appearance on screen now differs from what is saved: a preview not yet kept. */
  readonly hasUnsavedChanges = computed(() => {
    const saved = this.savedAppearance();
    const current = this.theme.settings();
    return (
      this.savedState() !== null &&
      (current.mode !== saved.mode ||
        current.density !== saved.density ||
        current.effects !== saved.effects ||
        current.textScale !== saved.textScale ||
        current.seeds.primary !== saved.seeds.primary)
    );
  });

  constructor() {
    effect(() => {
      if (this.auth.isReady()) {
        untracked(() => void this.pull());
      } else {
        untracked(() => this.forget());
      }
    });
  }

  /** Keeps what is on screen now: saves the whole set (the server replaces it) and remembers what the server stored. */
  async save(): Promise<AppearanceSaveResult> {
    const result = await this.preferences.trySave(preferencesFromAppearance(this.theme.settings()));
    if (result.ok) {
      this.savedState.set(result.values);
      return { ok: true };
    }
    return { ok: false, error: result.error };
  }

  /** Forgets the person's choices on the server, and shows the defaults. */
  async resetToDefaults(): Promise<AppearanceSaveResult> {
    try {
      await this.preferences.reset();
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
    this.savedState.set({});
    this.theme.replace(DEFAULT_APPEARANCE);
    return { ok: true };
  }

  /** Throws away a preview that was not saved: back to what the server holds. */
  revert(): void {
    this.theme.replace(this.savedAppearance());
  }

  private async pull(): Promise<void> {
    const session = ++this.session;
    try {
      const values = await this.preferences.load();
      // A sign-out (or another sign-in) while the call was in flight must not apply this answer.
      if (session === this.session && this.auth.isReady()) {
        this.savedState.set(values);
        this.theme.replace(appearanceFromPreferences(values));
      }
    } catch {
      // The preferences are a convenience: without them the browser's own copy stays on screen and the application works.
    }
  }

  private forget(): void {
    this.session++;
    if (this.savedState() !== null) {
      this.savedState.set(null);
      this.theme.reset();
    }
  }
}
