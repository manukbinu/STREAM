import { Component, inject } from '@angular/core';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidationErrors } from '@angular/forms';
import { Checkbox, FormModal, FormSection, TextInput, injectModal, type FormSaveResult } from '@erp/ui';
import { saveCall } from '../save-call';
import { SettingsApi } from '../settings-api';
import type { SettingsTheme, ThemeScope } from '../settings-models';

/** The longest name a theme may have: the server's limit. */
export const THEME_NAME_MAX = 60;

/** What the form is opened with: a new theme (the values of the look it saves, and who it may be for) or a theme to rename. */
export interface ThemeNameData {
  /** A theme to rename. Without it the form saves a new one. */
  readonly theme?: SettingsTheme;
  /** What a new theme holds: the colours, the colour theme, the depth and the effects of the look it saves. */
  readonly values?: Readonly<Record<string, string>>;
  /** A new theme is for everybody in the organization and cannot be anything else. */
  readonly scope?: ThemeScope;
  /** The person may share it with everybody: the form asks. */
  readonly canShare?: boolean;
}

const notBlank = (control: AbstractControl<string>): ValidationErrors | null => (control.value.trim() === '' ? { required: true } : null);

/**
 * Names a theme: saves the look on screen as a new one, or renames one that exists, in the record modal (docs/adr/0015). The server holds the name to its
 * rules (one to 60 characters, not the name of another of the owner's themes) and says in words what is wrong; its words appear beside the name.
 */
@Component({
  selector: 'erp-theme-name-form',
  imports: [ReactiveFormsModule, Checkbox, FormModal, FormSection, TextInput],
  templateUrl: './theme-name-form.html',
})
export class ThemeNameForm {
  private readonly api = inject(SettingsApi);
  private readonly modal = injectModal<ThemeNameData, SettingsTheme>();
  protected readonly data = this.modal.data;

  protected readonly renaming = this.data.theme !== undefined;
  protected readonly asksWhoFor = !this.renaming && this.data.scope === undefined && this.data.canShare === true;
  protected readonly maxLength = THEME_NAME_MAX;
  protected readonly successMessage = this.renaming ? 'Theme renamed.' : 'Theme saved.';
  protected readonly description = this.renaming
    ? 'Its colours stay as they are.'
    : this.data.scope === 'organization'
      ? 'Everybody in the organization will find it in Settings, Theme, and can apply it.'
      : 'You will find it in Settings, Theme, and can apply it again whenever you like.';

  protected readonly form = new FormGroup({
    name: new FormControl(this.data.theme?.name ?? '', { nonNullable: true, validators: [Validators.required, notBlank, Validators.maxLength(THEME_NAME_MAX)] }),
    shared: new FormControl(false, { nonNullable: true }),
  });

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<SettingsTheme>> => {
    const name = value.name.trim();
    const fieldFor = { 'theme.name_taken': 'name' };
    if (this.data.theme !== undefined) {
      return saveCall(this.api.updateTheme(this.data.theme, { name }), fieldFor);
    }

    const scope: ThemeScope = this.data.scope ?? (value.shared ? 'organization' : 'personal');
    return saveCall(this.api.createTheme({ name, scope, values: this.data.values ?? {} }), fieldFor);
  };
}
