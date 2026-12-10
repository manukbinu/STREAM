import { Component, computed, inject } from '@angular/core';
import { ThemeService, type SeedRole } from '@erp/theme';
import { Alert, Card, FormGrid, Page, PageHeader } from '@erp/ui';
import { SETTINGS_PAGES } from '../appearance-settings';
import { AppearanceActions } from '../appearance-actions/appearance-actions';
import { AppearanceField } from '../appearance-field/appearance-field';
import { AppearanceSample } from '../previews/appearance-sample';
import { CustomThemes } from '../themes/custom-themes';

/**
 * Settings, Theme: light or dark, the spacing, how many effects the interface uses and how deep they are, the five colours, and the looks a person saves
 * to use again (or the organization shares). Everything changes live, for the whole application, as a preview; Save keeps it on the person's account.
 *
 * The colours are held to what can be read (the theme engine's contrast guard): a combination that cannot is never put on the page, the colours that
 * cause it are named with their contrast and what to do, and Save is off until it is put right. What the organization has set for everybody is shown
 * switched off.
 */
@Component({
  selector: 'erp-theme-page',
  imports: [Alert, AppearanceActions, AppearanceField, AppearanceSample, Card, CustomThemes, FormGrid, Page, PageHeader],
  templateUrl: './theme.html',
  styleUrl: './theme.scss',
})
export class ThemePage {
  protected readonly theme = inject(ThemeService);
  protected readonly page = SETTINGS_PAGES.theme;

  protected readonly issues = this.theme.issues;
  /** What is wrong with each colour, in a sentence: under the control that chooses it. */
  protected readonly notes = computed(() => {
    const notes: Partial<Record<SeedRole, string>> = {};
    for (const issue of this.theme.issues()) {
      for (const role of issue.roles) {
        notes[role] ??= issue.summary;
      }
    }
    return notes;
  });
  /** The page the text has to be read on, when the person has chosen one. */
  protected readonly background = computed(() => this.theme.seeds().background);
}
