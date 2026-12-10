import { Component, computed, inject } from '@angular/core';
import { ThemeService } from '@erp/theme';
import { Avatar, Icon } from '@erp/ui';

let nextId = 0;

const LINES: readonly number[] = [92, 78, 86, 64, 90, 72, 82, 58, 88, 70];

/**
 * The top bar of the application, drawn in a small window of its own with what the person chose for it: its height, glass or solid, and whether it stays
 * in view as the page scrolls or goes away with it. The window can be scrolled, with the mouse or the keyboard, to see which. It is the shell's own
 * arrangement (the bar above a page that scrolls, or the two scrolling together) and its own tokens, so what is drawn here is what the shell does.
 */
@Component({
  selector: 'erp-navbar-preview',
  imports: [Avatar, Icon],
  templateUrl: './navbar-preview.html',
  styleUrl: './navbar-preview.scss',
})
export class NavbarPreview {
  protected readonly navbar = inject(ThemeService).navbar;
  protected readonly lines = LINES;
  protected readonly noteId = `erp-navbar-preview-note-${nextId++}`;

  protected readonly fixed = computed(() => this.navbar().position === 'fixed');
  protected readonly summary = computed(() => {
    const { style, height, position } = this.navbar();
    return `Preview of the top bar: ${height}, ${style}, ${position === 'fixed' ? 'stays in view' : 'scrolls away'}`;
  });
  protected readonly note = computed(() =>
    this.fixed() ? 'The top bar stays in view while the page scrolls. Scroll the preview to see it.' : 'The top bar scrolls away with the page. Scroll the preview to see it.',
  );
}
