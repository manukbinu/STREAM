import { NgOptimizedImage } from '@angular/common';
import { Component, DOCUMENT, DestroyRef, computed, inject, input, signal } from '@angular/core';
import type { LoginPageBranding } from '@erp/core';
import { NO_SEEDS, ThemeService, seedVariables } from '@erp/theme';
import { VisualPanel } from '../visual-panel/visual-panel';

/** From this width the page has room for pictures; under it (a phone) neither the product's photograph nor the organization's is shown, or fetched. */
const ROOM_FOR_PICTURES = '(min-width: 48rem)';

/**
 * The page the sign-in pages are on: a framed page split in two. The product panel (the first two thirds) is the product's own and never changes. The
 * sign-in panel (the last third) holds the page's form, which is this component's content, and is what the organization makes its own (Settings, Login
 * Page): a background colour, a background picture and an accent colour. The two pages outside the application (sign in, and choosing a new password) are
 * drawn in it. The frame never scrolls on a desktop or a tablet: a form that needs more room scrolls inside its panel.
 *
 *  - **The picture** is an image of the sign-in panel: it fills it, behind everything, and is the first thing fetched. Its room is the panel's, so nothing
 *    moves when it arrives; the colour behind it shows until it has. A dimming layer keeps the card readable on any picture.
 *  - **The accent** is the colour of the panel's buttons, links and focus ring. It is not used as it is: the theme engine derives, from it, the tones that
 *    read on the panel in both themes (a pale yellow becomes a deeper one, not an unreadable button), and they are put on the sign-in panel only, as a region
 *    of the current theme: nothing about it is kept or put anywhere else.
 *  - **With a colour or a picture behind it the form is on a see-through card** (`--_card-bg`), so what is written on it reads on whatever the organization
 *    chose.
 */
@Component({
  selector: 'erp-auth-frame',
  imports: [NgOptimizedImage, VisualPanel],
  templateUrl: './auth-frame.html',
  styleUrl: './auth-frame.scss',
})
export class AuthFrame {
  private readonly theme = inject(ThemeService);

  readonly branding = input.required<LoginPageBranding>();

  /** The theme of the whole page, which is a region of its own, with the product's colours. */
  protected readonly pageTheme = this.theme.resolvedTheme;
  /** The tones of the organization's accent, for both themes: the custom properties the theme's own colours are made from. */
  protected readonly accent = computed(() => {
    const colour = this.branding().accentColor;
    return colour === null ? null : seedVariables({ ...NO_SEEDS, primary: colour });
  });
  /** The sign-in panel is a region of the theme in force, so that its colours are made from the accent and not from the product's own. */
  protected readonly scheme = computed(() => (this.accent() === null ? null : this.theme.resolvedTheme()));
  protected readonly custom = computed(() => this.branding().backgroundColor !== null || this.branding().backgroundUrl !== null);

  /** Whether the window is wide enough for pictures (not a phone). */
  protected readonly wide = signal(true);
  protected readonly picture = computed(() => (this.wide() ? this.branding().backgroundUrl : null));

  constructor() {
    const query = inject(DOCUMENT).defaultView?.matchMedia?.(ROOM_FOR_PICTURES);
    if (query) {
      this.wide.set(query.matches);
      const onChange = (event: MediaQueryListEvent) => this.wide.set(event.matches);
      query.addEventListener('change', onChange);
      inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
    }
  }
}
