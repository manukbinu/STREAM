import { Component } from '@angular/core';
import { Card, Page, PageHeader } from '@erp/ui';
import { SETTINGS_PAGES } from '../appearance-settings';
import { AppearanceActions } from '../appearance-actions/appearance-actions';
import { AppearanceField } from '../appearance-field/appearance-field';

/**
 * Settings, Typography: the typeface, how large the text is and how heavy, everywhere. Every size in the application is relative, so one choice
 * scales it all (and the browser's own text size and zoom still apply on top). Applied live; Save keeps it on the person's account. What the
 * organization has set for everybody is shown switched off.
 */
@Component({
  selector: 'erp-typography-page',
  imports: [AppearanceActions, AppearanceField, Card, Page, PageHeader],
  templateUrl: './typography.html',
  styleUrl: './typography.scss',
})
export class TypographyPage {
  protected readonly page = SETTINGS_PAGES.typography;
}
