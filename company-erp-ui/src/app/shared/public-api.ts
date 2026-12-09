// The shared component library, imported everywhere as '@erp/ui'.
//
// Every reusable UI element (buttons and their standard actions such as Save and Cancel, form controls, tables, dialogs,
// cards, alerts, page layouts) is an `erp-*` component that is exported from here. Features never build their own and never
// import CDK, Aria or an icon package directly; ESLint enforces it. If a feature needs something that is missing, add it
// here first.
//
// Built so far (Stage 2): icon, spinner, button (and icon button), the named action buttons, form actions, card, alert.
// Each stage adds the components it needs.

export { Icon, type IconSize } from './components/icon/icon';
export { ICON_NAMES, type IconName } from './components/icon/icons';

export { Spinner, type SpinnerSize, type SpinnerTone } from './components/spinner/spinner';

export { Button, type ButtonSize, type ButtonType, type ButtonVariant } from './components/button/button';
export { IconButton } from './components/button/icon-button';

export { ACTION_PRESETS, type ActionName, type ActionPreset } from './actions/action-presets';
export { ActionButton } from './actions/action-button';
export {
  ACTION_BUTTONS,
  AddButton,
  ApproveButton,
  BackButton,
  CancelButton,
  CloseButton,
  DeleteButton,
  EditButton,
  ExportButton,
  ImportButton,
  PrintButton,
  RefreshButton,
  RejectButton,
  ResetButton,
  RestoreButton,
  SaveButton,
  SearchButton,
} from './actions/action-buttons';
export { FormActions } from './actions/form-actions';

export { Card } from './components/card/card';
export { Alert, type AlertTone } from './components/alert/alert';

export {
  PERMISSION_CHECKER,
  PERMISSION_DENIED_BEHAVIOR,
  type DeniedBehavior,
  type PermissionChecker,
} from './permissions/permission';
export { DEFAULT_UI_TEXT, UI_TEXT, type UiText } from './ui-text';
