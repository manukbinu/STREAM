import type { ApiError } from '@erp/core';
import { NO_SEEDS, seedVariables, type ResolvedTheme } from '@erp/theme';
import { formatBytes } from '@erp/ui';
import type { LoginPageInput, LoginPageSettings } from '../settings-models';

/** How long the headline and the message may be: the server's limits. */
export const HEADLINE_MAX = 80;
export const MESSAGE_MAX = 300;

/** The most a picture may weigh and measure, as the server holds them. */
export const LOGO_LIMITS = { maxBytes: 5_242_880, maxPixels: 2048 } as const;
export const BACKGROUND_LIMITS = { maxBytes: 5_242_880, maxPixels: 4096 } as const;

/** Above this a picture is worth a word: the sign-in page is the first thing anybody loads. */
export const HEAVY_PICTURE_BYTES = 512 * 1024;

/** What a picture the page has weighs, said beside it; nothing when there is none. */
export function weightNote(bytes: number | undefined): string {
  if (!bytes) {
    return '';
  }
  const weighs = `This picture weighs ${formatBytes(bytes)}.`;
  return bytes > HEAVY_PICTURE_BYTES ? `${weighs} Everybody who signs in loads it: a lighter one makes the page quicker.` : weighs;
}

/** What the page's form holds. */
export interface LoginPageText {
  readonly headline: string;
  readonly message: string;
  readonly accentColor: string | null;
  readonly backgroundColor: string | null;
}

const blankToNull = (text: string): string | null => (text.trim() === '' ? null : text);

/** What is sent for what the form holds and the pictures the page has: blanks are nothing, the lines of the message are kept, and its ends are tidied. */
export function inputOf(text: LoginPageText, logoAssetId: number | null, backgroundAssetId: number | null): LoginPageInput {
  return {
    headline: blankToNull(text.headline.trim()),
    message: blankToNull(text.message.replace(/\r\n?/g, '\n').trim()),
    accentColor: text.accentColor,
    backgroundColor: text.backgroundColor,
    logoAssetId,
    backgroundAssetId,
  };
}

/** What the server holds, as what is sent. */
export function inputOfSettings(settings: LoginPageSettings): LoginPageInput {
  return {
    headline: settings.headline,
    message: settings.message,
    accentColor: settings.accentColor,
    backgroundColor: settings.backgroundColor,
    logoAssetId: settings.logoAssetId,
    backgroundAssetId: settings.backgroundAssetId,
  };
}

/** Whether two pages say the same: the same words, colours and pictures. */
export function sameLoginPage(a: LoginPageInput, b: LoginPageInput): boolean {
  return (
    a.headline === b.headline &&
    a.message === b.message &&
    a.accentColor === b.accentColor &&
    a.backgroundColor === b.backgroundColor &&
    a.logoAssetId === b.logoAssetId &&
    a.backgroundAssetId === b.backgroundAssetId
  );
}

/**
 * Why a picture was not taken, in words beside the place it is uploaded: the server's own (it decides what a file is by reading it), else what is known
 * from the answer alone (the gateway stops a body that is too large before the server sees it, and says no more than that).
 */
export function uploadErrorText(error: ApiError, purpose: 'login-logo' | 'login-background'): string {
  const said = error.fieldErrors['file']?.[0];
  if (said !== undefined) {
    return said;
  }
  if (error.status === 413) {
    return `The file is too large to upload. A ${purpose === 'login-logo' ? 'logo' : 'background'} may be 5 MB.`;
  }
  return error.message;
}

/**
 * The colour the page's buttons really are, when it is not the one that was chosen: the theme engine moves a colour only as far as is needed for the
 * words on it to be read, and the page is shown with that one. `null` when the colour is used as it is, or there is none.
 */
export function adjustedAccent(accent: string | null, theme: ResolvedTheme): string | null {
  if (accent === null) {
    return null;
  }

  const used = seedVariables({ ...NO_SEEDS, primary: accent })[`--erp-seed-primary-${theme}-fill`];
  return used === undefined || used.toLowerCase() === accent.toLowerCase() ? null : used.toLowerCase();
}
