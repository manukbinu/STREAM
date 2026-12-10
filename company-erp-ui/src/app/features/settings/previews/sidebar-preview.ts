import { Component, computed, inject } from '@angular/core';
import { ThemeService } from '@erp/theme';
import { Icon, type IconName } from '@erp/ui';

interface Entry {
  readonly label: string;
  readonly icon: IconName;
  readonly current: boolean;
}

const ENTRIES: readonly Entry[] = [
  { label: 'Home', icon: 'house', current: false },
  { label: 'Companies', icon: 'building', current: false },
  { label: 'Users', icon: 'users', current: false },
  { label: 'Settings', icon: 'settings', current: true },
];

const LINES: readonly number[] = [88, 72, 80, 60, 84];

const STATE_NOTES = {
  expanded: 'The menu is beside the page, with its names.',
  collapsed: 'The menu is a narrow column of icons.',
  overlay: 'The menu is hidden until it is opened, as on a phone, and then it covers the page.',
} as const;

/**
 * The main menu, drawn in a small window of its own with what the person chose for it: beside the page, a narrow column of icons, or hidden until opened;
 * at the start or the end; glass or solid. It is the shell's own arrangement and its own tokens, so what is drawn here is what the shell does.
 */
@Component({
  selector: 'erp-sidebar-preview',
  imports: [Icon],
  templateUrl: './sidebar-preview.html',
  styleUrl: './sidebar-preview.scss',
})
export class SidebarPreview {
  protected readonly sidebar = inject(ThemeService).sidebar;
  protected readonly entries = ENTRIES;
  protected readonly lines = LINES;

  protected readonly summary = computed(() => {
    const { state, position, style } = this.sidebar();
    return `Preview of the menu: ${state}, at the ${position}, ${style}`;
  });
  protected readonly note = computed(() => `${STATE_NOTES[this.sidebar().state]} It is at the ${this.sidebar().position === 'start' ? 'start' : 'end'} of the page.`);
}
