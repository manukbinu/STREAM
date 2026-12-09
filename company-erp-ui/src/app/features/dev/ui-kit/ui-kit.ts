import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, forwardRef, inject, signal } from '@angular/core';
import { BRAND_PRESETS, ThemeService, type Density, type ResolvedTheme, type ThemeMode } from '@erp/theme';
import {
  ACTION_BUTTONS,
  ACTION_PRESETS,
  ActionButton,
  Alert,
  Button,
  Card,
  FormActions,
  ICON_NAMES,
  Icon,
  IconButton,
  PERMISSION_CHECKER,
  Spinner,
  type ActionName,
  type ButtonSize,
  type ButtonVariant,
  type PermissionChecker,
} from '@erp/ui';

interface Scene {
  readonly name: string;
  readonly theme: ResolvedTheme;
  readonly density: Density;
}

interface TokenGroup {
  readonly name: string;
  /** Names after `--erp-color-`. */
  readonly tokens: readonly string[];
}

/** The permission this page pretends the user lacks, until the switch in "Permissions" is turned on. */
const RESTRICTED = 'demo.restricted';

/**
 * The living UI kit: every shared component in every variant and state, for the people who build the application and for the
 * client reviewing the design system. Development builds only (see dev.routes.ts).
 *
 * It is a page like any other, built only from the shared library, and its own toolbar drives the real theme engine, so what
 * it shows is exactly what the Settings screens will change. The "Side by side" section pins each theme and density to a
 * region of the page, so every combination can be compared without switching.
 */
@Component({
  selector: 'erp-ui-kit',
  imports: [NgTemplateOutlet, ACTION_BUTTONS, ActionButton, Alert, Button, Card, FormActions, Icon, IconButton, Spinner],
  templateUrl: './ui-kit.html',
  styleUrl: './ui-kit.scss',
  // This page plays the part of the signed-in user's permissions, to show how buttons react to them.
  providers: [{ provide: PERMISSION_CHECKER, useExisting: forwardRef(() => UiKitPage) }],
})
export class UiKitPage implements PermissionChecker {
  private readonly destroyRef = inject(DestroyRef);
  protected readonly theme = inject(ThemeService);

  protected readonly brandPresets = BRAND_PRESETS;
  protected readonly icons = ICON_NAMES;
  protected readonly actions = Object.keys(ACTION_PRESETS) as ActionName[];
  protected readonly variants: readonly ButtonVariant[] = ['primary', 'secondary', 'ghost', 'danger', 'success'];
  protected readonly sizes: readonly ButtonSize[] = ['sm', 'md', 'lg'];
  protected readonly textSizes = ['xs', 'sm', 'base', 'lg', 'xl', '2xl', '3xl'] as const;
  protected readonly restricted = RESTRICTED;

  protected readonly scenes: readonly Scene[] = [
    { name: 'Light', theme: 'light', density: 'comfortable' },
    { name: 'Dark', theme: 'dark', density: 'comfortable' },
    { name: 'Light, compact', theme: 'light', density: 'compact' },
    { name: 'Dark, compact', theme: 'dark', density: 'compact' },
  ];

  protected readonly colorGroups: readonly TokenGroup[] = [
    { name: 'Surfaces', tokens: ['bg', 'surface', 'surface-raised', 'surface-sunken', 'surface-hover', 'surface-active'] },
    { name: 'Text and lines', tokens: ['text', 'text-muted', 'text-disabled', 'border', 'border-strong', 'focus-ring'] },
    { name: 'Brand', tokens: ['primary', 'primary-hover', 'primary-active', 'primary-text', 'primary-subtle', 'primary-border'] },
    { name: 'Success', tokens: ['success', 'success-hover', 'success-active', 'success-text', 'success-subtle', 'success-border'] },
    { name: 'Warning', tokens: ['warning', 'warning-hover', 'warning-active', 'warning-text', 'warning-subtle', 'warning-border'] },
    { name: 'Danger', tokens: ['danger', 'danger-hover', 'danger-active', 'danger-text', 'danger-subtle', 'danger-border'] },
    { name: 'Info', tokens: ['info', 'info-hover', 'info-active', 'info-text', 'info-subtle', 'info-border'] },
  ];

  // Demo state.
  protected readonly saving = signal(false);
  protected readonly allowed = signal(false);
  protected readonly noticeVisible = signal(true);
  protected readonly notes = signal<readonly string[]>([]);

  /** The part this page plays: the user lacks `demo.restricted` until the switch says otherwise. */
  can(permission: string): boolean {
    return permission !== RESTRICTED || this.allowed();
  }

  protected setMode(mode: ThemeMode): void {
    this.theme.setMode(mode);
  }

  protected setDensity(density: Density): void {
    this.theme.setDensity(density);
  }

  protected isBrand(seed: string): boolean {
    // The first preset is the built-in colour, so it is also "on" when nothing has been chosen.
    return (this.theme.primarySeed() ?? this.brandPresets[0].seed) === seed;
  }

  protected simulateSave(): void {
    this.saving.set(true);
    const timer = setTimeout(() => this.saving.set(false), 1500);
    this.destroyRef.onDestroy(() => clearTimeout(timer));
  }

  protected note(message: string): void {
    this.notes.update((notes) => [message, ...notes].slice(0, 3));
  }
}
