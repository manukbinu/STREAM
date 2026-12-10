import { NgOptimizedImage } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import type { LoginPageBranding } from '@erp/core';
import { NO_SEEDS, ThemeService, seedVariables } from '@erp/theme';

/**
 * The page the sign-in pages are on: the canvas, and the organization's own look for it (Settings, Login Page): a background colour, a background picture
 * and an accent colour. The two pages that are outside the application (sign in, and choosing a new password) are drawn in it, and the card of each is
 * its content.
 *
 *  - **The picture** is an image of the page: it fills the page, behind everything, and is the first thing fetched (it is what the eye sees first). Its
 *    room is the page's, so nothing moves when it arrives; the colour behind it shows until it has. A dimming layer keeps the card readable on any picture.
 *  - **The accent** is the colour of the page's buttons, links and mark. It is not used as it is: the theme engine derives, from it, the tones that read on
 *    the card in both themes (a pale yellow becomes a deeper one, not an unreadable button), and they are put on this page only, as a region of the current
 *    theme: nothing about it is kept or put on any other page.
 *  - **The card keeps a surface of its own** (`--_card-bg`): with a colour or a picture behind it the card is opaque, so what is written on it reads on
 *    whatever the organization chose to put behind it.
 */
@Component({
  selector: 'erp-auth-frame',
  imports: [NgOptimizedImage],
  templateUrl: './auth-frame.html',
  styleUrl: './auth-frame.scss',
})
export class AuthFrame {
  private readonly theme = inject(ThemeService);

  readonly branding = input.required<LoginPageBranding>();

  /** The tones of the accent, for both themes: the custom properties the theme's own colours are made from. */
  protected readonly accent = computed(() => {
    const colour = this.branding().accentColor;
    return colour === null ? null : seedVariables({ ...NO_SEEDS, primary: colour });
  });
  /** The page is a region of the theme in force, so that its colours are made from the accent and not from the application's own. */
  protected readonly scheme = computed(() => (this.accent() === null ? null : this.theme.resolvedTheme()));
  protected readonly custom = computed(() => this.branding().backgroundColor !== null || this.branding().backgroundUrl !== null);
}
