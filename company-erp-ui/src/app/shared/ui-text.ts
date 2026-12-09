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
  /** The accessible name of a modal's close button. */
  readonly close: string;
  /** The default label of the button that answers a confirmation question with yes. */
  readonly confirm: string;
  /** The default label of the button that answers it with no. */
  readonly cancel: string;
  /** The question asked when someone closes a form that has unsaved changes, and its two answers. */
  readonly discardTitle: string;
  readonly discardMessage: string;
  readonly discard: string;
  readonly keepEditing: string;

  // --- forms: the form controls and the form modal ---
  /** What a screen reader hears after the label of a required field. The visible mark is an asterisk and is hidden from it. */
  readonly required: string;
  readonly showPassword: string;
  readonly hidePassword: string;
  /** What a screen reader hears for the dash that stands in for an empty value in a read-only field. */
  readonly noValue: string;
  /** The word after the count of a text area that has a limit: "12 of 200 characters". */
  readonly characters: string;
  /** The form-level message when a save failed and the feature said nothing more specific (the form modal). */
  readonly saveFailed: string;

  // --- overlays: select, menu, popover, tooltip, toast ---
  /** The text a select shows when nothing is chosen. */
  readonly selectPlaceholder: string;
  readonly noOptions: string;
  readonly noMatches: string;
  /** The accessible name of the close button of a toast. */
  readonly dismissNotification: string;
  /** The accessible name of the region where toasts appear. */
  readonly notifications: string;
  /** The accessible name, and the placeholder, of the search box in the list of a searchable select. */
  readonly selectSearch: string;
  /** The accessible name of the button that empties a clearable select. */
  readonly selectClear: string;
  /** What a select says under itself when it is required and nothing is chosen. */
  readonly selectRequired: string;
  /** What a select says when its control is invalid for a reason it has no words for. */
  readonly selectInvalid: string;

  // --- display and navigation: breadcrumb, nav menu, empty states ---
  readonly breadcrumb: string;
  readonly mainMenu: string;
  /** The heading of the empty state on a placeholder page, and the sentence under it when the page does not bring its own. */
  readonly placeholderTitle: string;
  readonly placeholderDescription: string;
  /** What an error page says for each kind of error, until the page that shows it says something more specific. */
  readonly notFoundTitle: string;
  readonly notFoundDescription: string;
  readonly forbiddenTitle: string;
  readonly forbiddenDescription: string;
  readonly errorTitle: string;
  readonly errorDescription: string;
  readonly offlineTitle: string;
  readonly offlineDescription: string;
  /** The word before the number an error page shows for support: "Reference: 8f2a-91". */
  readonly referenceLabel: string;
}

export const DEFAULT_UI_TEXT: UiText = {
  loading: 'Loading',
  dismiss: 'Dismiss',
  noPermission: 'You do not have permission to do this.',
  close: 'Close',
  confirm: 'Confirm',
  cancel: 'Cancel',
  discardTitle: 'Discard changes?',
  discardMessage: 'You have changes that are not saved. If you close now, they are lost.',
  discard: 'Discard',
  keepEditing: 'Keep editing',

  required: 'required',
  showPassword: 'Show password',
  hidePassword: 'Hide password',
  noValue: 'Not set',
  characters: 'characters',
  saveFailed: 'The changes could not be saved. Try again in a moment.',

  selectPlaceholder: 'Select',
  noOptions: 'No options',
  noMatches: 'No matches',
  dismissNotification: 'Dismiss notification',
  notifications: 'Notifications',
  selectSearch: 'Search',
  selectClear: 'Clear selection',
  selectRequired: 'This field is required.',
  selectInvalid: 'This value is not valid.',

  breadcrumb: 'Breadcrumb',
  mainMenu: 'Main menu',
  placeholderTitle: 'Not built yet',
  placeholderDescription: 'This area is not built yet. It arrives in a later stage.',
  notFoundTitle: 'Page not found',
  notFoundDescription: 'The page you asked for does not exist or has moved.',
  forbiddenTitle: 'Not allowed',
  forbiddenDescription: 'You do not have permission to open this page.',
  errorTitle: 'Something went wrong',
  errorDescription: 'This page could not be shown. Try again in a moment.',
  offlineTitle: 'You are offline',
  offlineDescription: 'Check your connection. This page works again as soon as you are back online.',
  referenceLabel: 'Reference',
};

export const UI_TEXT = new InjectionToken<UiText>('UI_TEXT', { factory: () => DEFAULT_UI_TEXT });
