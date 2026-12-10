import { Component } from '@angular/core';
import { Card, FormGrid, Page, PageHeader } from '@erp/ui';
import { SETTINGS_PAGES } from '../appearance-settings';
import { AppearanceActions } from '../appearance-actions/appearance-actions';
import { AppearanceField } from '../appearance-field/appearance-field';
import { SidebarPreview } from '../previews/sidebar-preview';

/**
 * Settings, Sidebar: the main menu: beside the page, a narrow column of icons, or hidden until it is opened; at the start or at the end; glass or solid.
 * The whole application changes as a person chooses (on a phone the menu is always the drawer, whatever is chosen), and the preview draws the menu in a
 * window of its own. Save keeps it on the person's account.
 */
@Component({
  selector: 'erp-sidebar-page',
  imports: [AppearanceActions, AppearanceField, Card, FormGrid, Page, PageHeader, SidebarPreview],
  templateUrl: './sidebar.html',
  styles: ':host { display: contents; }',
})
export class SidebarPage {
  protected readonly page = SETTINGS_PAGES.sidebar;
}
