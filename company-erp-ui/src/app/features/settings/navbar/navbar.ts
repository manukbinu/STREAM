import { Component } from '@angular/core';
import { Card, FormGrid, Page, PageHeader } from '@erp/ui';
import { SETTINGS_PAGES } from '../appearance-settings';
import { AppearanceActions } from '../appearance-actions/appearance-actions';
import { AppearanceField } from '../appearance-field/appearance-field';
import { NavbarPreview } from '../previews/navbar-preview';

/**
 * Settings, Navbar: the bar along the top of every page: glass or solid, how tall, and whether it stays in view as the page scrolls. The whole
 * application changes as a person chooses, and the preview shows the bar in a window of its own that can be scrolled. Save keeps it on the person's account.
 */
@Component({
  selector: 'erp-navbar-page',
  imports: [AppearanceActions, AppearanceField, Card, FormGrid, NavbarPreview, Page, PageHeader],
  templateUrl: './navbar.html',
  styles: ':host { display: contents; }',
})
export class NavbarPage {
  protected readonly page = SETTINGS_PAGES.navbar;
}
