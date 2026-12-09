import { InjectionToken } from '@angular/core';

/**
 * The few words the library shows on its own (accessible names and short messages), as opposed to the words of the screens that
 * use it. They live in one place so that a second language is one provider away, not a hunt through templates.
 */
export interface UiText {
  /** What a screen reader says for a spinner. */
  readonly loading: string;
  /** The accessible name of an alert's close button. */
  readonly dismiss: string;
  /** Why a button is switched off when the user lacks the permission for it. */
  readonly noPermission: string;
}

export const DEFAULT_UI_TEXT: UiText = {
  loading: 'Loading',
  dismiss: 'Dismiss',
  noPermission: 'You do not have permission to do this.',
};

export const UI_TEXT = new InjectionToken<UiText>('UI_TEXT', { factory: () => DEFAULT_UI_TEXT });
