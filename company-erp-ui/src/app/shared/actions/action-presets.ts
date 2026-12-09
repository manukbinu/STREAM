import type { ButtonType, ButtonVariant } from '../components/button/button';
import type { IconName } from '../components/icon/icons';

/**
 * How a standard action looks and behaves, defined once. Every screen's Save, Cancel and Delete is built from this, so changing
 * "Save" here changes it everywhere, and no two screens can disagree about what a Delete button is.
 */
export interface ActionPreset {
  readonly label: string;
  readonly icon: IconName;
  readonly variant: ButtonVariant;
  /** `submit` for actions that send the surrounding form (Save, Search); `reset` clears it; the rest never touch a form. */
  readonly type: ButtonType;
  /** Shown as an icon alone; the label then becomes the accessible name. */
  readonly iconOnly?: boolean;
}

export const ACTION_PRESETS = {
  save: { label: 'Save', icon: 'save', variant: 'primary', type: 'submit' },
  cancel: { label: 'Cancel', icon: 'x', variant: 'secondary', type: 'button' },
  // Create mode only: saves, then clears the form for the next record (docs/adr/0015). It is not a submit: the form modal decides.
  saveAndNew: { label: 'Save and New', icon: 'copy-plus', variant: 'secondary', type: 'button' },
  add: { label: 'Add', icon: 'plus', variant: 'primary', type: 'button' },
  edit: { label: 'Edit', icon: 'pencil', variant: 'secondary', type: 'button' },
  delete: { label: 'Delete', icon: 'trash-2', variant: 'danger', type: 'button' },
  restore: { label: 'Restore', icon: 'undo-2', variant: 'secondary', type: 'button' },
  back: { label: 'Back', icon: 'arrow-left', variant: 'ghost', type: 'button' },
  close: { label: 'Close', icon: 'x', variant: 'ghost', type: 'button', iconOnly: true },
  reset: { label: 'Reset', icon: 'rotate-ccw', variant: 'secondary', type: 'reset' },
  search: { label: 'Search', icon: 'search', variant: 'primary', type: 'submit' },
  refresh: { label: 'Refresh', icon: 'refresh-cw', variant: 'secondary', type: 'button' },
  export: { label: 'Export', icon: 'download', variant: 'secondary', type: 'button' },
  import: { label: 'Import', icon: 'upload', variant: 'secondary', type: 'button' },
  print: { label: 'Print', icon: 'printer', variant: 'secondary', type: 'button' },
  approve: { label: 'Approve', icon: 'check', variant: 'success', type: 'button' },
  reject: { label: 'Reject', icon: 'circle-x', variant: 'danger', type: 'button' },
  // The life cycle of a financial year or period (docs/adr/0017): Draft, Open, Closed, Locked. The icon of each is also the icon of the status it
  // leads to. They are raised, not filled: the one filled action of a view is Save. (`close` is the button that dismisses a modal, so closing
  // a year is `closeOut`; the screen gives its button the words that say what it closes, "Close year".)
  open: { label: 'Open', icon: 'unlock', variant: 'secondary', type: 'button' },
  closeOut: { label: 'Close', icon: 'circle-check', variant: 'secondary', type: 'button' },
  lock: { label: 'Lock', icon: 'lock', variant: 'secondary', type: 'button' },
  reopen: { label: 'Reopen', icon: 'rotate-ccw', variant: 'secondary', type: 'button' },
  // Not a button of its own: the navigation uses it for the Logout entry that always closes the main menu.
  logout: { label: 'Log out', icon: 'log-out', variant: 'ghost', type: 'button' },
} as const satisfies Record<string, ActionPreset>;

export type ActionName = keyof typeof ACTION_PRESETS;
