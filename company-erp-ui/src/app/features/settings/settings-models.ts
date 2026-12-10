import type { PreferenceKey } from '@erp/core';

/** Who a theme is for: the person who saved it, or everybody in the organization. */
export type ThemeScope = 'personal' | 'organization';

/**
 * A named look (`/api/v1/settings/themes`): the colours, the colour theme, the depth and the effects level of an appearance, and nothing else. Applying
 * one puts its values on screen as a preview; saving keeps them as the person's own choices.
 */
export interface SettingsTheme {
  readonly id: number;
  readonly name: string;
  readonly scope: ThemeScope;
  /** Setting to value: only the settings a theme may hold (`THEME_KEYS`). */
  readonly values: Readonly<Record<string, string>>;
  /** What a change of it must say it was made on: the server refuses a change made on an older one. */
  readonly version: number;
}

/** What a theme is saved with. The scope is chosen once: it never changes. */
export interface ThemeInput {
  readonly name: string;
  readonly scope?: ThemeScope;
  readonly values: Readonly<Record<string, string>>;
}

/** What the organization says about one setting: a default value (or none) and whether people may change it. */
export interface PolicyEntry {
  readonly value: string | null;
  readonly locked: boolean;
}

/** `GET /api/v1/settings/organization-defaults`: only the settings the organization says something about. */
export type OrganizationDefaults = Readonly<Partial<Record<PreferenceKey, PolicyEntry>>>;

/** What the sign-in page's pictures are for. A logo is at most 1 MB and 1024 pixels a side; a background at most 4 MB and 4096. */
export type MediaPurpose = 'login-logo' | 'login-background';

/** An uploaded picture, as the server describes it (`POST /api/v1/settings/media` answers with one, and so does the login page). */
export interface MediaAsset {
  readonly id: number;
  readonly purpose: MediaPurpose;
  /** The name the file had when it was uploaded, tidied: for showing only. */
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
  readonly width: number;
  readonly height: number;
  /** Where anybody can fetch it from: `/api/v1/public/media/{id}`. */
  readonly url: string;
}

/** What an upload is doing: how far it has got, and, at the end, the picture the server made of it (already on the sign-in page). */
export type UploadEvent = { readonly kind: 'progress'; readonly fraction: number } | { readonly kind: 'done'; readonly media: MediaAsset };

/** `GET /api/v1/settings/login-page`. */
export interface LoginPageSettings {
  readonly headline: string | null;
  readonly message: string | null;
  readonly accentColor: string | null;
  readonly backgroundColor: string | null;
  readonly logoAssetId: number | null;
  readonly backgroundAssetId: number | null;
  readonly logo: MediaAsset | null;
  readonly background: MediaAsset | null;
}

/**
 * What the sign-in page is saved with. It replaces everything: what is left out is cleared, and a picture is kept only if the id the page has is
 * named (a picture that is left out is deleted, and cannot be brought back).
 */
export interface LoginPageInput {
  readonly headline: string | null;
  readonly message: string | null;
  readonly accentColor: string | null;
  readonly backgroundColor: string | null;
  readonly logoAssetId: number | null;
  readonly backgroundAssetId: number | null;
}
