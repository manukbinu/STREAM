import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, forwardRef, inject, signal } from '@angular/core';
import { BRAND_PRESETS, ThemeService, type Density, type EffectsLevel, type ResolvedTheme, type ThemeMode } from '@erp/theme';
import {
  ACTION_BUTTONS,
  ACTION_PRESETS,
  ActionButton,
  Alert,
  Button,
  Card,
  ConfirmService,
  FormActions,
  ICON_NAMES,
  Icon,
  IconButton,
  ModalService,
  PERMISSION_CHECKER,
  Skeleton,
  Spinner,
  type ActionName,
  type ButtonSize,
  type ButtonVariant,
  type PermissionChecker,
} from '@erp/ui';
import { DemoForm, demoFields, type DemoFormData } from './demo-form';
import { KitActivitySection } from './sections/activity-section';
import { KitDataSection } from './sections/data-section';
import { KitDisplaySection } from './sections/display-section';
import { KitFiguresSection } from './sections/figures-section';
import { KitFinancialSection } from './sections/financial-section';
import { KitFormsSection } from './sections/forms-section';
import { KitNavigationSection } from './sections/navigation-section';
import { KitOverlaysSection } from './sections/overlays-section';
import { KitPersonalizationSection } from './sections/personalization-section';
import { KitShellSection } from './sections/shell-section';
import { KitTreeSection } from './sections/tree-section';

interface Scene {
  readonly name: string;
  readonly theme: ResolvedTheme;
  readonly density: Density;
}

/** One of the modal demonstrations: a button, and what it opens. */
interface ModalDemo {
  readonly name: string;
  readonly note: string;
  readonly open: () => void;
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
  imports: [
    NgTemplateOutlet,
    ACTION_BUTTONS,
    ActionButton,
    Alert,
    Button,
    Card,
    FormActions,
    Icon,
    IconButton,
    Skeleton,
    Spinner,
    KitActivitySection,
    KitDataSection,
    KitDisplaySection,
    KitFiguresSection,
    KitFinancialSection,
    KitFormsSection,
    KitNavigationSection,
    KitOverlaysSection,
    KitPersonalizationSection,
    KitShellSection,
    KitTreeSection,
  ],
  templateUrl: './ui-kit.html',
  styleUrl: './ui-kit.scss',
  // This page plays the part of the signed-in user's permissions, to show how buttons react to them.
  providers: [{ provide: PERMISSION_CHECKER, useExisting: forwardRef(() => UiKitPage) }],
})
export class UiKitPage implements PermissionChecker {
  private readonly destroyRef = inject(DestroyRef);
  private readonly modals = inject(ModalService);
  private readonly confirm = inject(ConfirmService);
  protected readonly theme = inject(ThemeService);

  protected readonly brandPresets = BRAND_PRESETS;
  protected readonly icons = ICON_NAMES;
  protected readonly actions = Object.keys(ACTION_PRESETS) as ActionName[];
  protected readonly variants: readonly ButtonVariant[] = ['primary', 'secondary', 'ghost', 'danger', 'success'];
  protected readonly sizes: readonly ButtonSize[] = ['sm', 'md', 'lg'];
  protected readonly effectLevels: readonly { readonly level: EffectsLevel; readonly name: string }[] = [
    { level: 'full', name: 'Full effects' },
    { level: 'reduced', name: 'Reduced' },
    { level: 'off', name: 'Off' },
  ];
  protected readonly skeletonRows = [72, 54, 63];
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
    { name: 'Secondary', tokens: ['secondary', 'secondary-hover', 'secondary-active', 'secondary-text', 'secondary-subtle', 'secondary-border'] },
    { name: 'Accent', tokens: ['accent', 'accent-hover', 'accent-active', 'accent-text', 'accent-subtle', 'accent-border'] },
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
  /** What the last modal demonstration reported when it closed. */
  protected readonly modalResult = signal('Nothing opened yet.');

  protected readonly modalDemos: readonly ModalDemo[] = [
    {
      name: 'Small',
      note: 'Three fields: a compact, one-column modal, centred.',
      open: () => this.openForm('Small', { title: 'Add supplier category', data: { fields: demoFields(3) } }),
    },
    {
      name: 'Medium',
      note: 'Six fields: wider, two columns, anchored near the top.',
      open: () => this.openForm('Medium', { title: 'Add company', description: 'A company owns branches, users and documents.', data: { fields: demoFields(6) } }),
    },
    {
      name: 'Large',
      note: 'Twelve fields in three sections.',
      open: () =>
        this.openForm('Large', {
          title: 'Add user',
          description: 'The user receives an email to set a password.',
          data: { fields: demoFields(12, { groups: ['Identity', 'Contact', 'Access'], tall: 1 }) },
        }),
    },
    {
      name: 'Extra large',
      note: 'A table of lines asks for the room, whatever the field count.',
      open: () =>
        this.openForm('Extra large', {
          title: 'Create purchase order',
          data: { fields: demoFields(6, { groups: ['Header', 'Terms'] }), lines: true },
        }),
    },
    {
      name: 'Full screen',
      note: 'Only ever asked for: a record that needs the whole window.',
      open: () =>
        this.openForm('Full screen', {
          title: 'Create purchase order',
          size: 'fullscreen',
          data: { fields: demoFields(14, { groups: ['Header', 'Supplier', 'Terms'] }), lines: true },
        }),
    },
    {
      name: 'Scrolling body',
      note: 'Thirty fields in a medium modal: the header and footer stay in view.',
      open: () => this.openForm('Scrolling body', { title: 'Add company', size: 'md', data: { fields: demoFields(30) } }),
    },
    {
      name: 'Save and New',
      note: 'Create mode: saves, then starts over for the next record.',
      open: () => this.openForm('Save and New', { title: 'Add company', saveAndNew: true, data: { fields: demoFields(5) } }),
    },
    {
      name: 'View',
      note: 'Read-only, with a record and a status. Edit opens the same record for editing.',
      open: () => this.openRecord('view'),
    },
    {
      name: 'Edit',
      note: 'The same form, filled with the record.',
      open: () => this.openRecord('edit'),
    },
    {
      name: 'A modal over a modal',
      note: 'The first is dimmed and made inert; the second does not blur again.',
      open: () =>
        this.openForm('A modal over a modal', {
          title: 'Add supplier',
          data: { fields: demoFields(5), nested: true },
        }),
    },
    {
      name: 'Ask a question',
      note: 'Yes or no: Enter answers yes.',
      open: () =>
        void this.ask('Ask a question', {
          title: 'Publish the price list?',
          message: 'Suppliers can see it as soon as it is published.',
          confirmLabel: 'Publish',
          cancelLabel: 'Not yet',
        }),
    },
    {
      name: 'Ask about a deletion',
      note: 'The safe answer has the focus and the fill, so Enter by reflex does no harm.',
      open: () =>
        void this.ask('Ask about a deletion', {
          title: 'Delete this company?',
          message: 'Its branches are deleted too, and it cannot be undone.',
          confirmLabel: 'Delete',
          cancelLabel: 'Keep it',
          tone: 'danger',
        }),
    },
    {
      name: 'Ask about several things',
      note: 'What is to be read before the answer, one thing to a line.',
      open: () =>
        void this.ask('Ask about several things', {
          title: 'Send the order?',
          message: 'Two things are worth a look first.',
          points: ['The delivery date is a public holiday.', 'The last price is older than ninety days.'],
          confirmLabel: 'Send',
          cancelLabel: 'Go back',
        }),
    },
  ];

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

  protected setEffects(level: EffectsLevel): void {
    this.theme.setEffects(level);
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

  private openForm(name: string, config: { title: string; description?: string; size?: 'fullscreen' | 'md'; saveAndNew?: boolean; data: DemoFormData }): void {
    const ref = this.modals.open<DemoForm, string, DemoFormData>(DemoForm, { mode: 'create', ...config });
    ref.closed.subscribe((result) => this.modalResult.set(`${name}: ${result ? `closed with "${result}"` : 'dismissed, nothing saved'}.`));
  }

  /** A company that already exists, in `view` or `edit`. Edit from the view opens the edit. */
  private openRecord(mode: 'view' | 'edit'): void {
    const fields = demoFields(6);
    const values = Object.fromEntries(fields.map((field, index) => [field.id, ['Northwind Trading', 'NWT', 'United Arab Emirates', 'AED', 'accounts@northwind.example', '+971 4 555 0100'][index]]));
    const ref = this.modals.open<DemoForm, string, DemoFormData>(DemoForm, {
      mode,
      title: mode === 'view' ? 'Northwind Trading' : 'Edit company',
      recordLabel: 'NWT',
      status: { label: 'Active', tone: 'success' },
      data: { fields, values },
    });
    ref.closed.subscribe((result) => {
      if (result === 'edit') {
        this.openRecord('edit');
        return;
      }
      this.modalResult.set(`${mode === 'view' ? 'View' : 'Edit'}: ${result ? `closed with "${result}"` : 'dismissed, nothing saved'}.`);
    });
  }

  private async ask(name: string, options: Parameters<ConfirmService['ask']>[0]): Promise<void> {
    const yes = await this.confirm.ask(options);
    this.modalResult.set(`${name}: the answer was ${yes ? 'yes' : 'no'}.`);
  }
}
