import { Component } from '@angular/core';
import { Card, FormGrid, Page, PageHeader } from '@erp/ui';
import { SETTINGS_PAGES } from '../appearance-settings';
import { AppearanceActions } from '../appearance-actions/appearance-actions';
import { AppearanceField } from '../appearance-field/appearance-field';
import { AppearanceSample } from '../previews/appearance-sample';
import { WidthPreview } from '../previews/width-preview';

/**
 * Settings, Layout: how wide a page's content gets, how round the corners are, and the look of cards, buttons, fields, tables and icons. The whole
 * application changes as a person chooses, and the preview is made of the real components. Save keeps it on the person's account.
 */
@Component({
  selector: 'erp-layout-page',
  imports: [AppearanceActions, AppearanceField, AppearanceSample, Card, FormGrid, Page, PageHeader, WidthPreview],
  templateUrl: './layout.html',
  styleUrl: './layout.scss',
})
export class LayoutPage {
  protected readonly page = SETTINGS_PAGES.layout;
}
