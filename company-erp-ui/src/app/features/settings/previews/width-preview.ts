import { Component, computed, inject } from '@angular/core';
import { ThemeService, type ContentWidth } from '@erp/theme';

/** What each width is, in the words of the person who chose it: the widest a page's content gets (`--erp-page-max-width`, tokens/_options.scss). */
const WIDTHS: Readonly<Record<ContentWidth, string>> = {
  narrow: 'Content is at most 64 rem wide, and stays in a column in the middle on a wide screen.',
  default: 'Content is at most 80 rem wide, and stays in a column in the middle on a wide screen.',
  wide: 'Content is at most 100 rem wide, and stays in a column in the middle on a wide screen.',
  full: 'Content has no limit: it uses the whole width of the screen.',
};

/**
 * How wide a page's content gets on a wide screen, as a screen with a column in it. The share is the width's rem of a screen of 120 rem
 * (tokens/_options.scss has the rems); a page that asks for its own width (a form, a wide table) keeps what it asked for, and this is for the rest.
 */
@Component({
  selector: 'erp-width-preview',
  template: `
    <div class="preview">
      <div class="screen" role="img" [attr.aria-label]="caption()" [attr.data-width]="width()"><span class="column"></span></div>
      <p class="note">{{ caption() }}</p>
    </div>
  `,
  styleUrl: './width-preview.scss',
})
export class WidthPreview {
  private readonly theme = inject(ThemeService);
  protected readonly width = computed(() => this.theme.layout().contentWidth);
  protected readonly caption = computed(() => WIDTHS[this.width()]);
}
