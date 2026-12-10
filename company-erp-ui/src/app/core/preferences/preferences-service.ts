import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../http/api-error';
import { API_PREFIX } from '../http/api-paths';

/** The keys the server accepts (`PreferenceRegistry` in the Administration service): a typed, closed list. */
export const PREFERENCE_KEYS = [
  'appearance.mode',
  'appearance.density',
  'appearance.effects',
  'appearance.depth',
  'appearance.primary',
  'appearance.secondary',
  'appearance.accent',
  'appearance.background',
  'appearance.text',
  'typography.family',
  'typography.scale',
  'typography.weight',
  'navbar.style',
  'navbar.height',
  'navbar.position',
  'sidebar.state',
  'sidebar.position',
  'sidebar.style',
  'layout.contentWidth',
  'layout.radius',
  'layout.cardStyle',
  'layout.buttonStyle',
  'layout.tableStyle',
  'layout.iconSize',
  'layout.fieldStyle',
] as const;

export type PreferenceKey = (typeof PREFERENCE_KEYS)[number];

/** The values a person has chosen themselves. A key that is absent has no explicit value: the default applies. */
export type PreferenceValues = Readonly<Partial<Record<PreferenceKey, string>>>;

/**
 * How the interface looks to the signed-in person, and why (`GET /api/v1/settings/appearance`): the layers the server resolved it from, so that a
 * screen can show what the organization has said and what the person may not change.
 */
export interface AppearanceState {
  /** What applies: the application's own default, then the organization's, then the person's; a locked setting is the organization's whatever the person chose. */
  readonly values: PreferenceValues;
  /** What the organization set as the default of a setting. */
  readonly defaults: PreferenceValues;
  /** The settings the organization has locked: people cannot change them. Never the text size or the effects level (accessibility). */
  readonly locked: readonly PreferenceKey[];
  /** What the person chose and saved, including a choice made before its setting was locked: it is kept, and not used while the lock lasts. */
  readonly own: PreferenceValues;
}

interface PreferencesBody {
  readonly settings: Readonly<Record<string, unknown>>;
}

interface AppearanceBody {
  readonly values?: unknown;
  readonly defaults?: unknown;
  readonly locked?: unknown;
  readonly own?: unknown;
}

/** Keeps what the server sent only where it is a key and a string we know: a newer server never breaks an older page. */
function readValues(settings: unknown): PreferenceValues {
  const result: Partial<Record<PreferenceKey, string>> = {};
  const source = typeof settings === 'object' && settings !== null ? (settings as Readonly<Record<string, unknown>>) : {};
  for (const key of PREFERENCE_KEYS) {
    const value = source[key];
    if (typeof value === 'string') {
      result[key] = value;
    }
  }
  return result;
}

function readKeys(keys: unknown): readonly PreferenceKey[] {
  return Array.isArray(keys) ? PREFERENCE_KEYS.filter((key) => keys.includes(key)) : [];
}

/**
 * The signed-in person's own preferences, kept on the server so that they follow the person to any device, and how the organization's defaults and
 * locks shape what they see. Any signed-in user may read and write their own; the server validates every value, refuses unknown keys and refuses a
 * value for a setting the organization has locked. Applying them to the interface is the shell's business (it owns the theme engine); this only
 * moves them.
 */
@Service()
export class PreferencesService {
  private readonly http = inject(HttpClient);

  /** What applies to the person, and where it comes from: the defaults of the organization, its locks and their own choices. Throws an `ApiError`. */
  async loadAppearance(): Promise<AppearanceState> {
    const body = await firstValueFrom(this.http.get<AppearanceBody>(`${API_PREFIX}/settings/appearance`));
    return { values: readValues(body?.values), defaults: readValues(body?.defaults), locked: readKeys(body?.locked), own: readValues(body?.own) };
  }

  /**
   * Replaces the whole set. Resolves to what the server stored (normalised); throws an `ApiError` (400 with a field per bad key, and the code
   * `settings.locked` when a setting the organization has locked is in it).
   */
  async save(values: PreferenceValues): Promise<PreferenceValues> {
    const response = await firstValueFrom(this.http.put<PreferencesBody>(`${API_PREFIX}/settings/preferences`, { settings: values }));
    return readValues(response?.settings);
  }

  /** Forgets the person's explicit values, so every default applies again. */
  async reset(): Promise<void> {
    await firstValueFrom(this.http.delete<void>(`${API_PREFIX}/settings/preferences`));
  }

  /** `save`, as a result instead of a throw, for a screen that shows the failure. */
  async trySave(values: PreferenceValues): Promise<{ readonly ok: true; readonly values: PreferenceValues } | { readonly ok: false; readonly error: ApiError }> {
    try {
      return { ok: true, values: await this.save(values) };
    } catch (cause) {
      return { ok: false, error: ApiError.from(cause) };
    }
  }
}
