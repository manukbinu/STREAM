// The shared component library, imported everywhere as '@erp/ui'.
//
// Every reusable UI element (buttons and their standard actions such as Save and Cancel, form controls, tables, dialogs,
// cards, alerts, page layouts) is an `erp-*` component that is exported from here. Features never build their own and never
// import CDK, Aria or an icon package directly; ESLint enforces it. If a feature needs something that is missing, add it
// here first.
//
// Built so far (Stage 2): icon, spinner, skeleton, button (and icon button), the named action buttons, form actions, card, alert,
// and the modal system (docs/adr/0015) that every record form, edit and view opens in. Each stage adds the components it needs.

export { Icon, type IconSize } from './components/icon/icon';
export { ICON_NAMES, isIconName, type IconName } from './components/icon/icons';

export { Spinner, type SpinnerSize, type SpinnerTone } from './components/spinner/spinner';
export { Skeleton, type SkeletonShape } from './components/skeleton/skeleton';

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
  CloseOutButton,
  DeleteButton,
  EditButton,
  ExportButton,
  ImportButton,
  LockButton,
  OpenButton,
  PrintButton,
  RefreshButton,
  RejectButton,
  ReopenButton,
  ResetButton,
  RestoreButton,
  SaveAndNewButton,
  SaveButton,
  SearchButton,
} from './actions/action-buttons';
export { FormActions } from './actions/form-actions';

export { Card } from './components/card/card';
export { Alert, type AlertTone } from './components/alert/alert';

export { ConfirmService, ModalService } from './modal/modal-service';
export { ModalRef } from './modal/modal-ref';
export { injectModal } from './modal/inject-modal';
export { ModalAutofocus, ModalFooter, ModalMinSize, ModalWeight } from './modal/modal-directives';
export { MODAL_SIZE_LIMITS, ModalSizing, modalSizeForWeight, type ContentModalSize } from './modal/modal-sizing';
export type {
  ConfirmOptions,
  ReasonOptions,
  ModalConfig,
  ModalHeader,
  ModalMode,
  ModalSize,
  ModalStatus,
  ModalStatusTone,
} from './modal/modal-types';

export {
  PERMISSION_CHECKER,
  PERMISSION_DENIED_BEHAVIOR,
  type DeniedBehavior,
  type PermissionChecker,
} from './permissions/permission';
export { FILE_EXPORTER, type ExportParams, type FileExporter } from './files/file-exporter';
export { DEFAULT_UI_TEXT, UI_TEXT, type UiText } from './ui-text';

// Groups added in Stage 4 (docs/ui-library.md): form controls, overlays, display and page scaffolding, navigation.
export * from './forms';
export * from './overlays';
export * from './display';
export * from './navigation';
export * from './data';
export * from './records';
export * from './tree';

// The dashboard (docs/adr/0064): the stat tile, the bar list and the meter.
export * from './figures';

// Stage 7 (activity logging): the date range picker, the diff viewer, the timeline, the keyset paginator and the disclosure. Each folder has an index of its own.
export * from './forms/date-range-picker';
export * from './data/diff-viewer';
export * from './data/timeline';
export * from './data/keyset-paginator';
export * from './display/disclosure';
