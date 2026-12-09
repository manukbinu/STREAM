import { Component } from '@angular/core';
import { Button } from '../components/button/button';
import { ActionButtonBase, fixed } from './action-button-base';

// The standard actions, one named component each: `<erp-save-button />`, `<erp-cancel-button (action)="cancel()" />`.
// What each one looks like is decided once, in ACTION_PRESETS. Their content replaces the default label:
// `<erp-save-button>Save company</erp-save-button>`. Inputs, the (action) output and permission handling are shared
// (see ActionButtonBase and erp-button).

@Component({
  selector: 'erp-save-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class SaveButton extends ActionButtonBase {
  protected readonly presetName = fixed('save');
}

@Component({
  selector: 'erp-save-and-new-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class SaveAndNewButton extends ActionButtonBase {
  protected readonly presetName = fixed('saveAndNew');
}

@Component({
  selector: 'erp-cancel-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class CancelButton extends ActionButtonBase {
  protected readonly presetName = fixed('cancel');
}

@Component({
  selector: 'erp-add-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class AddButton extends ActionButtonBase {
  protected readonly presetName = fixed('add');
}

@Component({
  selector: 'erp-edit-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class EditButton extends ActionButtonBase {
  protected readonly presetName = fixed('edit');
}

@Component({
  selector: 'erp-delete-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class DeleteButton extends ActionButtonBase {
  protected readonly presetName = fixed('delete');
}

@Component({
  selector: 'erp-restore-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class RestoreButton extends ActionButtonBase {
  protected readonly presetName = fixed('restore');
}

@Component({
  selector: 'erp-back-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class BackButton extends ActionButtonBase {
  protected readonly presetName = fixed('back');
}

@Component({
  selector: 'erp-close-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class CloseButton extends ActionButtonBase {
  protected readonly presetName = fixed('close');
}

@Component({
  selector: 'erp-reset-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class ResetButton extends ActionButtonBase {
  protected readonly presetName = fixed('reset');
}

@Component({
  selector: 'erp-search-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class SearchButton extends ActionButtonBase {
  protected readonly presetName = fixed('search');
}

@Component({
  selector: 'erp-refresh-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class RefreshButton extends ActionButtonBase {
  protected readonly presetName = fixed('refresh');
}

@Component({
  selector: 'erp-export-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class ExportButton extends ActionButtonBase {
  protected readonly presetName = fixed('export');
}

@Component({
  selector: 'erp-import-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class ImportButton extends ActionButtonBase {
  protected readonly presetName = fixed('import');
}

@Component({
  selector: 'erp-print-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class PrintButton extends ActionButtonBase {
  protected readonly presetName = fixed('print');
}

@Component({
  selector: 'erp-approve-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class ApproveButton extends ActionButtonBase {
  protected readonly presetName = fixed('approve');
}

@Component({
  selector: 'erp-reject-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class RejectButton extends ActionButtonBase {
  protected readonly presetName = fixed('reject');
}

@Component({
  selector: 'erp-open-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class OpenButton extends ActionButtonBase {
  protected readonly presetName = fixed('open');
}

/** Closes a financial year or period (Open to Closed). Not `erp-close-button`, which dismisses a modal. */
@Component({
  selector: 'erp-close-out-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class CloseOutButton extends ActionButtonBase {
  protected readonly presetName = fixed('closeOut');
}

@Component({
  selector: 'erp-lock-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class LockButton extends ActionButtonBase {
  protected readonly presetName = fixed('lock');
}

@Component({
  selector: 'erp-reopen-button',
  imports: [Button],
  templateUrl: './action-button.html',
  styles: ':host { display: contents; }',
})
export class ReopenButton extends ActionButtonBase {
  protected readonly presetName = fixed('reopen');
}

/** All of them, for `imports: [ACTION_BUTTONS]` where a screen uses several. */
export const ACTION_BUTTONS = [
  SaveButton,
  SaveAndNewButton,
  CancelButton,
  AddButton,
  EditButton,
  DeleteButton,
  RestoreButton,
  BackButton,
  CloseButton,
  ResetButton,
  SearchButton,
  RefreshButton,
  ExportButton,
  ImportButton,
  PrintButton,
  ApproveButton,
  RejectButton,
  OpenButton,
  CloseOutButton,
  LockButton,
  ReopenButton,
] as const;
