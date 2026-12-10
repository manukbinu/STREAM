import { NgOptimizedImage } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { NO_SEEDS, ThemeService, seedVariables } from '@erp/theme';
import { Button, Checkbox, Icon, PasswordInput, TextInput } from '@erp/ui';

/**
 * The sign-in page as the organization has it so far, drawn in a window of its own: its background (colour or picture), its accent, and the card with the
 * logo, the name, the headline and the message. It is made as the sign-in page is made (the accent as a region of the theme, with the tones the engine
 * derives from it; an opaque card over a colour or a picture), and with the same components, so what is drawn here is what the visitor will see. It is a picture:
 * nothing in it can be reached, and a screen reader is not told of it (the form that makes it is what is read).
 */
@Component({
  selector: 'erp-sign-in-preview',
  imports: [NgOptimizedImage, Button, Checkbox, Icon, PasswordInput, TextInput],
  templateUrl: './sign-in-preview.html',
  styleUrl: './sign-in-preview.scss',
})
export class SignInPreview {
  private readonly theme = inject(ThemeService);

  /** The name the page is for: the company's, or the application's. */
  readonly name = input.required<string>();
  readonly headline = input<string | null>(null);
  readonly message = input<string | null>(null);
  readonly accentColor = input<string | null>(null);
  readonly backgroundColor = input<string | null>(null);
  readonly logoUrl = input<string | null>(null);
  readonly backgroundUrl = input<string | null>(null);

  protected readonly accent = computed(() => {
    const colour = this.accentColor();
    return colour === null ? null : seedVariables({ ...NO_SEEDS, primary: colour });
  });
  protected readonly scheme = computed(() => (this.accent() === null ? null : this.theme.resolvedTheme()));
  protected readonly custom = computed(() => this.backgroundColor() !== null || this.backgroundUrl() !== null);
}
