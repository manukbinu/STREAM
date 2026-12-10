import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  BACKGROUND_PRESETS,
  BRAND_PRESETS,
  BUILT_IN_SEEDS,
  DEPTH_LEVELS,
  FIELD_STYLES,
  FONT_FACES,
  FONT_FAMILIES,
  FONT_WEIGHTS,
  type FontFamily,
  ICON_SCALES,
  RADIUS_SCALES,
  SURFACE_STYLES,
  TABLE_STYLES,
  TEXT_PRESETS,
  ThemeService,
  type SeedRole,
} from '@erp/theme';
import { Alert, Button, Card, ColorPicker, IconButton, ImageUpload, SegmentedControl, Slider, Select, StatusBadge, TextInput, type ColorPreset, type SegmentedOption, type SelectOption } from '@erp/ui';

/** A small picture (64 by 64, with a see-through ground) for "an image that is already in use". Made once, for this page. */
const IMAGE_IN_USE = 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAABF0lEQVR42u3bsRECMRADQFdCRh/0QoEURAfQA09ExjC2TxI+nzTj+KVN327NcRwHkPP1eShPqbHLoKw6XAKRZTwFIdt4KELW8RCE7ONDCLuMn0YoDbDb+GEEAxjAAHUB1KXuj9daCOyxvWcrgJHhbAg5QGQ8A0EKgBiPRpABIMcjESQAjPEoBDoAczwCwQBMAMX4KIIBDGAAA/zM6XI7Zo5y/OfM9KQBqBFmOxrAAAYwAA1AhRDpZwA2ABsh2k0CwEJA9JIBoBFQnaQAKARkHzlAFAHd5S8AMxCsDl3/B5kI31BU3+r+O6wEUB4DGMAArSzC8D3B8gA7IYTuC5cenx0B+mag9PhsCPS3Q2WHr4Tih4qO4yDyBj9sKc7eBPfkAAAAAElFTkSuQmCC';

/** One setting of the Settings module, as a row of choices that drives the real theme engine. */
interface Choice<T extends string = string> {
  readonly id: string;
  readonly label: string;
  readonly options: readonly SegmentedOption<T>[];
  get(): T;
  set(value: T): void;
}

/** The five colours a person can choose, with what they are, and the presets that suit them. */
interface Seed {
  readonly role: SeedRole;
  readonly label: string;
  /** What the colour is when nothing is chosen: the swatch shows it. */
  readonly builtIn: string | null;
  readonly presets?: readonly ColorPreset[];
}

const words = (value: string) => value.charAt(0).toUpperCase() + value.slice(1).replace(/-/g, ' ');
const optionsOf = <T extends string>(values: readonly T[]): readonly SegmentedOption<T>[] => values.map((value) => ({ value, label: words(value) }));

/**
 * The UI kit's cards for what Stage 8 added to the library: the colour picker, the slider and the image upload, and the options of the Settings module that
 * every component answers to. The page (ui-kit.html) only places it.
 *
 * "Options" drives the real theme engine, as the Settings screens do: every choice is applied to the whole page, so any component on it (the tables, the cards,
 * the fields) can be looked at with each option, in light and dark, at every effects level. (The options of the top bar and the sidebar are not here: only the
 * application's shell has either.) The colours go through the contrast guard: one that cannot be read is
 * not put on the page, and the card says why. "Reset every setting" is the engine's `resetAll()`.
 */
@Component({
  selector: 'erp-kit-personalization',
  imports: [FormsModule, ReactiveFormsModule, Alert, Button, Card, ColorPicker, IconButton, ImageUpload, SegmentedControl, Select, Slider, StatusBadge, TextInput],
  templateUrl: './personalization-section.html',
  styleUrl: './personalization-section.scss',
})
export class KitPersonalizationSection {
  protected readonly theme = inject(ThemeService);

  // --- colour picker ---
  protected readonly passing = new FormControl<string | null>('#3a2a10');
  protected readonly failing = new FormControl<string | null>('#c9c9c9');
  protected readonly optional = new FormControl<string | null>(null);
  protected readonly needed = new FormControl<string | null>(null, { validators: [Validators.required] });
  protected readonly disabledColour = new FormControl<string | null>({ value: '#0d9488', disabled: true });
  protected readonly readonlyColour = new FormControl<string | null>('#e11d48');
  protected readonly brand = signal<string | null>('#7c3aed');
  protected readonly brandText = computed(() => this.brand() ?? 'nothing (the built-in colour)');
  protected readonly backgroundPresets: readonly ColorPreset[] = BACKGROUND_PRESETS.map((preset) => ({ name: preset.name, value: preset.seed }));
  protected readonly textPresets: readonly ColorPreset[] = TEXT_PRESETS.map((preset) => ({ name: preset.name, value: preset.seed }));
  protected readonly brandPresets: readonly ColorPreset[] = BRAND_PRESETS.map((preset) => ({ name: preset.name, value: preset.seed }));

  // --- slider ---
  protected readonly percent = new FormControl<number | null>(35);
  protected readonly depth = new FormControl<number | null>(1);
  protected readonly decimals = new FormControl<number | null>(0.3);
  protected readonly missing = new FormControl<number | null>(null, { validators: [Validators.required] });
  protected readonly disabledSlider = new FormControl<number | null>({ value: 60, disabled: true });
  protected readonly readonlySlider = new FormControl<number | null>(2);
  protected readonly depthWords = ['Subtle', 'Default', 'Strong'];
  protected readonly volume = signal<number | null>(7);
  protected readonly percentText = (value: number) => `${value} percent`;

  // --- image upload ---
  protected readonly logo = new FormControl<File | null>(null);
  protected readonly background = new FormControl<File | null>(null);
  protected readonly required = new FormControl<File | null>(null, { validators: [Validators.required] });
  protected readonly disabledUpload = new FormControl<File | null>({ value: null, disabled: true });
  protected readonly readonlyUpload = new FormControl<File | null>(null);
  protected readonly inUse = IMAGE_IN_USE;
  protected readonly inUseShown = signal(true);
  protected readonly sending = signal(false);
  protected readonly serverSays = 'The server did not accept that picture: its colours are not supported.';

  protected removeInUse(): void {
    this.inUseShown.set(false);
  }

  protected bringBackInUse(): void {
    this.inUseShown.set(true);
  }

  protected send(): void {
    this.sending.set(true);
    setTimeout(() => this.sending.set(false), 1800);
  }

  // --- the options of the Settings module ---
  protected readonly seeds: readonly Seed[] = [
    { role: 'primary', label: 'Primary colour', builtIn: BUILT_IN_SEEDS.primary, presets: this.brandPresets },
    { role: 'secondary', label: 'Secondary colour', builtIn: BUILT_IN_SEEDS.secondary },
    { role: 'accent', label: 'Accent colour', builtIn: BUILT_IN_SEEDS.accent },
    { role: 'background', label: 'Page background', builtIn: null, presets: this.backgroundPresets },
    { role: 'text', label: 'Text colour', builtIn: null, presets: this.textPresets },
  ];

  /** The colour the text is measured against: the page the person chose, or the built-in one. */
  protected readonly textAgainst = computed(() => this.theme.seeds().background ?? (this.theme.resolvedTheme() === 'dark' ? '#0f1626' : '#e8edf5'));
  protected readonly issues = computed(() => this.theme.issues());

  protected readonly choices: readonly Choice[] = [
    this.choice('depth', 'Depth', optionsOf(DEPTH_LEVELS), () => this.theme.depth(), (value) => this.theme.patch({ depth: value })),
    this.choice('radius', 'Corners', optionsOf(RADIUS_SCALES), () => this.theme.layout().radius, (value) => this.theme.patch({ layout: { radius: value } })),
    this.choice('card', 'Cards', optionsOf(SURFACE_STYLES), () => this.theme.layout().cardStyle, (value) => this.theme.patch({ layout: { cardStyle: value } })),
    this.choice('button', 'Buttons', optionsOf(SURFACE_STYLES), () => this.theme.layout().buttonStyle, (value) => this.theme.patch({ layout: { buttonStyle: value } })),
    this.choice('table', 'Tables', optionsOf(TABLE_STYLES), () => this.theme.layout().tableStyle, (value) => this.theme.patch({ layout: { tableStyle: value } })),
    this.choice('field', 'Fields', optionsOf(FIELD_STYLES), () => this.theme.layout().fieldStyle, (value) => this.theme.patch({ layout: { fieldStyle: value } })),
    this.choice('icons', 'Icons', optionsOf(ICON_SCALES), () => this.theme.layout().iconSize, (value) => this.theme.patch({ layout: { iconSize: value } })),
    this.choice('weight', 'Text weight', optionsOf(FONT_WEIGHTS), () => this.theme.fontWeight(), (value) => this.theme.patch({ fontWeight: value })),
  ];

  /** Six names do not fit a row of segments: the font is chosen from a list. */
  protected readonly fonts: readonly SelectOption<FontFamily>[] = FONT_FAMILIES.map((family) => ({ value: family, label: FONT_FACES[family].name }));

  protected readonly sample = new FormControl('Type here');
  protected readonly tones = ['neutral', 'success', 'warning', 'danger', 'info', 'secondary', 'accent'] as const;

  protected setFont(family: FontFamily | null): void {
    if (family !== null) {
      this.theme.setFontFamily(family);
    }
  }

  protected setSeed(role: SeedRole, value: string | null): void {
    this.theme.setSeed(role, value);
  }

  protected resetAll(): void {
    this.theme.resetAll();
  }

  private choice<T extends string>(id: string, label: string, options: readonly SegmentedOption<T>[], get: () => T, set: (value: T) => void): Choice<T> {
    return { id, label, options, get, set };
  }
}
