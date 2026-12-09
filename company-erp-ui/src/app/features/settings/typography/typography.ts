import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ThemeService, type TextScale } from '@erp/theme';
import { Card, Page, PageHeader, SegmentedControl, type SegmentedOption } from '@erp/ui';
import { AppearanceActions } from '../appearance-actions/appearance-actions';

const SIZES: readonly SegmentedOption<TextScale>[] = [
  { value: 'small', label: 'Small' },
  { value: 'default', label: 'Default' },
  { value: 'large', label: 'Large' },
  { value: 'larger', label: 'Larger' },
];

/**
 * Settings, Typography: how large the text is, everywhere. Every size in the application is relative, so one choice scales it all
 * (and the browser's own text size and zoom still apply on top). Applied live; Save keeps it on the person's account.
 */
@Component({
  selector: 'erp-typography-page',
  imports: [FormsModule, AppearanceActions, Card, Page, PageHeader, SegmentedControl],
  templateUrl: './typography.html',
  styleUrl: './typography.scss',
})
export class TypographyPage {
  protected readonly theme = inject(ThemeService);
  protected readonly sizes = SIZES;
}
