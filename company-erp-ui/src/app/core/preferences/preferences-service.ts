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
  'appearance.primary',
  'typography.scale',
] as const;

export type PreferenceKey = (typeof PREFERENCE_KEYS)[number];

/** The values a person has chosen themselves. A key that is absent has no explicit value: the default applies. */
export type PreferenceValues = Readonly<Partial<Record<PreferenceKey, string>>>;

interface PreferencesBody {
  readonly settings: Readonly<Record<string, unknown>>;
}

/** Keeps what the server sent only where it is a key and a string we know: a newer server never breaks an older page. */
function readValues(body: PreferencesBody | null | undefined): PreferenceValues {
  const result: Partial<Record<PreferenceKey, string>> = {};
  for (const key of PREFERENCE_KEYS) {
    const value = body?.settings?.[key];
    if (typeof value === 'string') {
      result[key] = value;
    }
  }
  return result;
}

/**
 * The signed-in person's own preferences, kept on the server so that they follow the person to any device. Any signed-in user may read and
 * write their own; the server validates every value and refuses unknown keys. Applying them to the interface is the shell's business
 * (it owns the theme engine); this only moves them.
 */
@Service()
export class PreferencesService {
  private readonly http = inject(HttpClient);

  /** Throws an `ApiError`. */
  async load(): Promise<PreferenceValues> {
    return readValues(await firstValueFrom(this.http.get<PreferencesBody>(`${API_PREFIX}/settings/preferences`)));
  }

  /** Replaces the whole set. Resolves to what the server stored (normalised); throws an `ApiError` (400 with a field per bad key). */
  async save(values: PreferenceValues): Promise<PreferenceValues> {
    const response = await firstValueFrom(this.http.put<PreferencesBody>(`${API_PREFIX}/settings/preferences`, { settings: values }));
    return readValues(response);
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
