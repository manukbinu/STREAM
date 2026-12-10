import { HttpClient, HttpEventType } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX, PREFERENCE_KEYS, type PreferenceKey } from '@erp/core';
import { filter, map, type Observable } from 'rxjs';
import type {
  LoginPageInput,
  LoginPageSettings,
  MediaAsset,
  MediaPurpose,
  OrganizationDefaults,
  SettingsTheme,
  ThemeInput,
  ThemeScope,
  UploadEvent,
} from './settings-models';

const record = (value: unknown): Readonly<Record<string, unknown>> => (typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : {});
const text = (value: unknown): string | null => (typeof value === 'string' ? value : null);
const whole = (value: unknown): number | null => (typeof value === 'number' && Number.isFinite(value) ? value : null);

/** The organization's policy as the server sent it: the settings this page knows, each with its default (or none) and whether it is locked. */
function readDefaults(body: unknown): OrganizationDefaults {
  const settings = record(record(body)['settings']);
  const result: Partial<Record<PreferenceKey, { value: string | null; locked: boolean }>> = {};
  for (const key of PREFERENCE_KEYS) {
    const entry = settings[key];
    if (typeof entry === 'object' && entry !== null) {
      const { value, locked } = entry as Record<string, unknown>;
      result[key] = { value: text(value), locked: locked === true };
    }
  }
  return result;
}

function readTheme(value: unknown): SettingsTheme | null {
  const theme = record(value);
  const id = whole(theme['id']);
  const name = text(theme['name']);
  const version = whole(theme['version']);
  if (id === null || name === null || version === null) {
    return null;
  }

  const values: Record<string, string> = {};
  for (const [key, setting] of Object.entries(record(theme['values']))) {
    if (typeof setting === 'string') {
      values[key] = setting;
    }
  }
  const scope: ThemeScope = theme['scope'] === 'organization' ? 'organization' : 'personal';
  return { id, name, scope, values, version };
}

/** A theme the server must have sent: the answer to a save that has no theme in it is a fault, which the screen words as any other failure. */
function expectTheme(body: unknown): SettingsTheme {
  const theme = readTheme(body);
  if (theme === null) {
    throw new Error('The server did not describe the theme it kept.');
  }
  return theme;
}

function readMedia(value: unknown): MediaAsset | null {
  const media = record(value);
  const id = whole(media['id']);
  const url = text(media['url']);
  const purpose = media['purpose'];
  if (id === null || url === null || (purpose !== 'login-logo' && purpose !== 'login-background')) {
    return null;
  }

  return {
    id,
    purpose,
    fileName: text(media['fileName']) ?? '',
    contentType: text(media['contentType']) ?? '',
    size: whole(media['size']) ?? 0,
    width: whole(media['width']) ?? 0,
    height: whole(media['height']) ?? 0,
    url,
  };
}

function readLoginPage(value: unknown): LoginPageSettings {
  const page = record(value);
  const logo = readMedia(page['logo']);
  const background = readMedia(page['background']);
  return {
    headline: text(page['headline']),
    message: text(page['message']),
    accentColor: text(page['accentColor']),
    backgroundColor: text(page['backgroundColor']),
    logoAssetId: logo?.id ?? whole(page['logoAssetId']),
    backgroundAssetId: background?.id ?? whole(page['backgroundAssetId']),
    logo,
    background,
  };
}

/**
 * The calls of the Settings module beyond a person's own preferences (`PreferencesService`): the organization's defaults and locks, the themes, the
 * sign-in page and the pictures it shows. Each is for the whole organization or for the person, never for a company (the working context is not sent).
 * Every failure is an `ApiError`; a screen switches on its `code` and hands the `fieldErrors` to the controls.
 */
@Service()
export class SettingsApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_PREFIX}/settings`;

  // --- the organization's defaults and locks ---

  organizationDefaults(): Observable<OrganizationDefaults> {
    return this.http.get<unknown>(`${this.base}/organization-defaults`).pipe(map(readDefaults));
  }

  /** Replaces everything the organization says: a setting that is left out is no longer said anything about. A setting that cannot be locked is refused. */
  saveOrganizationDefaults(defaults: OrganizationDefaults): Observable<OrganizationDefaults> {
    return this.http.put<unknown>(`${this.base}/organization-defaults`, { settings: defaults }).pipe(map(readDefaults));
  }

  // --- themes ---

  /** The person's own, by name, then the organization's. */
  themes(): Observable<readonly SettingsTheme[]> {
    return this.http.get<unknown>(`${this.base}/themes`).pipe(map((body) => (Array.isArray(body) ? body.map(readTheme).filter((theme): theme is SettingsTheme => theme !== null) : [])));
  }

  createTheme(input: ThemeInput): Observable<SettingsTheme> {
    return this.http.post<unknown>(`${this.base}/themes`, input).pipe(map(expectTheme));
  }

  /** `version` is the one the theme was read at. */
  updateTheme(theme: SettingsTheme, changes: { readonly name: string }): Observable<SettingsTheme> {
    return this.http
      .put<unknown>(`${this.base}/themes/${theme.id}`, { name: changes.name, scope: theme.scope, values: theme.values, version: theme.version })
      .pipe(map(expectTheme));
  }

  deleteTheme(id: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/themes/${id}`);
  }

  // --- the sign-in page ---

  loginPage(): Observable<LoginPageSettings> {
    return this.http.get<unknown>(`${this.base}/login-page`).pipe(map(readLoginPage));
  }

  saveLoginPage(input: LoginPageInput): Observable<LoginPageSettings> {
    return this.http.put<unknown>(`${this.base}/login-page`, input).pipe(map(readLoginPage));
  }

  /**
   * Sends a picture for the sign-in page. It is a request of its own, and it puts the picture on the page at once, in place of the one it had (which is
   * deleted): the answer is the picture, with the id the page must name from then on. The server decides what the file is by reading it.
   */
  uploadMedia(purpose: MediaPurpose, file: File): Observable<UploadEvent> {
    const form = new FormData();
    form.append('purpose', purpose);
    form.append('file', file, file.name);

    return this.http.post<unknown>(`${this.base}/media`, form, { observe: 'events', reportProgress: true }).pipe(
      map((event): UploadEvent | null => {
        if (event.type === HttpEventType.UploadProgress) {
          return { kind: 'progress', fraction: event.total ? Math.min(1, event.loaded / event.total) : 0 };
        }
        if (event.type === HttpEventType.Response) {
          const media = readMedia(event.body);
          if (media !== null) {
            return { kind: 'done', media };
          }
          throw new Error('The server did not describe the picture it kept.');
        }
        return null;
      }),
      filter((event): event is UploadEvent => event !== null),
    );
  }
}
