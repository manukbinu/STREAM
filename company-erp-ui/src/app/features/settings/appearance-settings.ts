import type { PreferenceKey } from '@erp/core';
import { BACKGROUND_PRESETS, BRAND_PRESETS, BUILT_IN_SEEDS, FONT_FACES, FONT_FAMILIES, TEXT_PRESETS, type FontFamily, type SeedRole } from '@erp/theme';
import type { ColorPreset, IconName } from '@erp/ui';

// What the Settings screens know about each setting of the registry (`PreferenceRegistry` on the server): what it is called, how it is chosen and what
// the choices are. The personal screens (Typography, Theme, Navbar, Sidebar, Layout) and the organization's defaults are all made from this one table,
// so a setting is the same control with the same words wherever it is asked for. `appearance-settings.spec.ts` proves it agrees with the engine's own lists
// of what each setting can be, and with the keys the server has.

/** One choice of a setting. */
export interface SettingOption {
  readonly value: string;
  readonly label: string;
  readonly icon?: IconName;
  /** For a font: the face the name is shown in. */
  readonly fontFamily?: string;
}

interface SettingBase {
  readonly key: PreferenceKey;
  /** What it is called: the label of its control. */
  readonly label: string;
  /** What it does, in a sentence: under its control. */
  readonly help: string;
  /**
   * Whether an organization may lock it. The text size and the effects level are accessibility settings: people always keep the choice of them, and the
   * server refuses a lock on either.
   */
  readonly lockable: boolean;
}

/** A few choices, side by side. */
export interface ChoiceSetting extends SettingBase {
  readonly kind: 'choice';
  readonly options: readonly SettingOption[];
}

/** Too many names to fit side by side, each shown in its own face: a list. */
export interface FontSetting extends SettingBase {
  readonly kind: 'font';
  readonly options: readonly SettingOption[];
}

/** One of the five colours. */
export interface ColourSetting extends SettingBase {
  readonly kind: 'colour';
  readonly role: SeedRole;
  /** The colour it is when nothing is chosen, as the swatch shows it; none for a page background and text, which are the built-in surfaces. */
  readonly builtIn: string | null;
  readonly presets: readonly ColorPreset[];
}

export type SettingDefinition = ChoiceSetting | FontSetting | ColourSetting;

/** The face a font's name is shown in. The system font is the interface's own stack, so it is named too: else it would take the face the interface has now. */
export function fontStack(family: FontFamily): string {
  const face = FONT_FACES[family].face;
  return face === null ? 'var(--erp-font-family-system)' : `'${face}', var(--erp-font-family-system)`;
}

const choice = (key: PreferenceKey, label: string, help: string, options: readonly (readonly [value: string, label: string, icon?: IconName])[], lockable = true): ChoiceSetting => ({
  kind: 'choice',
  key,
  label,
  help,
  lockable,
  options: options.map(([value, name, icon]) => (icon === undefined ? { value, label: name } : { value, label: name, icon })),
});

const colour = (key: PreferenceKey, role: SeedRole, label: string, help: string, builtIn: string | null, presets: readonly ColorPreset[]): ColourSetting => ({
  kind: 'colour',
  key,
  role,
  label,
  help,
  lockable: true,
  builtIn,
  presets,
});

const presetsOf = (presets: readonly { readonly name: string; readonly seed: string }[]): readonly ColorPreset[] => presets.map((preset) => ({ name: preset.name, value: preset.seed }));

const BRAND = presetsOf(BRAND_PRESETS);
const BACKGROUNDS = presetsOf(BACKGROUND_PRESETS);
const TEXTS = presetsOf(TEXT_PRESETS);

/** Every setting of the registry, in the order the screens show them. */
export const SETTINGS: readonly SettingDefinition[] = [
  choice(
    'appearance.mode',
    'Colour theme',
    'Light, dark, or whatever your device is set to.',
    [
      ['light', 'Light', 'sun'],
      ['dark', 'Dark', 'moon'],
      ['system', 'Match my device', 'monitor'],
    ],
  ),
  choice('appearance.density', 'Spacing', 'Compact fits more on the screen.', [
    ['comfortable', 'Comfortable'],
    ['compact', 'Compact'],
  ]),
  choice(
    'appearance.effects',
    'Visual effects',
    'Depth, blur and see-through panels. Choose Reduced or Off on a slow computer, or if you find them distracting.',
    [
      ['full', 'Full'],
      ['reduced', 'Reduced'],
      ['off', 'Off'],
    ],
    false,
  ),
  choice('appearance.depth', 'Depth', 'How deep the raised and pressed surfaces look.', [
    ['subtle', 'Subtle'],
    ['default', 'Default'],
    ['strong', 'Strong'],
  ]),
  colour('appearance.primary', 'primary', 'Brand colour', 'Buttons, links and highlights follow it. It is adjusted where needed so text stays easy to read.', BUILT_IN_SEEDS.primary, BRAND),
  colour('appearance.secondary', 'secondary', 'Secondary colour', 'Secondary badges, and a soft glow on the page behind everything.', BUILT_IN_SEEDS.secondary, BRAND),
  colour('appearance.accent', 'accent', 'Accent colour', 'Accent badges, and a second soft glow on the page.', BUILT_IN_SEEDS.accent, BRAND),
  colour('appearance.background', 'background', 'Page background', 'The colour behind everything. Whether the application is light or dark follows it.', null, BACKGROUNDS),
  colour('appearance.text', 'text', 'Text colour', 'The colour of the words on the page. It must be easy to read on the background.', null, TEXTS),
  {
    kind: 'font',
    key: 'typography.family',
    label: 'Typeface',
    help: 'The letters of the whole application. The fonts come with it: nothing is loaded from the internet.',
    lockable: true,
    options: FONT_FAMILIES.map((family) => ({ value: family, label: FONT_FACES[family].name, fontFamily: fontStack(family) })),
  },
  choice(
    'typography.scale',
    'Text size',
    'Everything in the application grows or shrinks together.',
    [
      ['small', 'Small'],
      ['default', 'Default'],
      ['large', 'Large'],
      ['larger', 'Larger'],
    ],
    false,
  ),
  choice('typography.weight', 'Text weight', 'Medium is a little heavier, which some people find easier to read.', [
    ['regular', 'Regular'],
    ['medium', 'Medium'],
  ]),
  choice('navbar.style', 'Style', 'Glass lets the page show through the top bar. Solid is a plain surface.', [
    ['glass', 'Glass'],
    ['solid', 'Solid'],
  ]),
  choice('navbar.height', 'Height', 'How tall the top bar is.', [
    ['compact', 'Compact'],
    ['default', 'Default'],
    ['tall', 'Tall'],
  ]),
  choice('navbar.position', 'Position', 'Fixed keeps the top bar in view. Scrolling lets it scroll away with the page.', [
    ['fixed', 'Fixed'],
    ['scrolling', 'Scrolling'],
  ]),
  choice(
    'sidebar.state',
    'Menu',
    'Expanded shows the menu beside the page. Collapsed keeps a narrow column of icons. Overlay hides it until you open it, as on a phone.',
    [
      ['expanded', 'Expanded', 'panel-left'],
      ['collapsed', 'Collapsed', 'panel-left-close'],
      ['overlay', 'Overlay', 'menu'],
    ],
  ),
  choice('sidebar.position', 'Side', 'Start is the left, or the right in a language that is read from right to left.', [
    ['start', 'Start'],
    ['end', 'End'],
  ]),
  choice('sidebar.style', 'Style', 'Glass lets the page show through the menu. Solid is a plain surface.', [
    ['glass', 'Glass'],
    ['solid', 'Solid'],
  ]),
  choice('layout.contentWidth', 'Content width', 'How wide the content of a page may be on a wide screen.', [
    ['narrow', 'Narrow'],
    ['default', 'Default'],
    ['wide', 'Wide'],
    ['full', 'Full'],
  ]),
  choice('layout.radius', 'Corners', 'How round the corners of cards, buttons and fields are.', [
    ['sharp', 'Sharp'],
    ['default', 'Default'],
    ['round', 'Round'],
  ]),
  choice('layout.cardStyle', 'Cards', 'Raised cards have depth. Flat ones are a plain bordered surface.', [
    ['raised', 'Raised'],
    ['flat', 'Flat'],
  ]),
  choice('layout.buttonStyle', 'Buttons', 'Raised buttons look pressable. Flat ones are a plain bordered surface.', [
    ['raised', 'Raised'],
    ['flat', 'Flat'],
  ]),
  choice('layout.tableStyle', 'Tables', 'Striped tables tint every second row.', [
    ['plain', 'Plain'],
    ['striped', 'Striped'],
  ]),
  choice('layout.iconSize', 'Icons', 'How large the icons are.', [
    ['small', 'Small'],
    ['default', 'Default'],
    ['large', 'Large'],
  ]),
  choice('layout.fieldStyle', 'Fields', 'Inset fields look pressed in. Outlined ones are a plain bordered surface.', [
    ['inset', 'Inset'],
    ['outlined', 'Outlined'],
  ]),
];

const BY_KEY: ReadonlyMap<PreferenceKey, SettingDefinition> = new Map(SETTINGS.map((setting) => [setting.key, setting]));

/** What the screens know about a setting. */
export function settingOf(key: PreferenceKey): SettingDefinition {
  const setting = BY_KEY.get(key);
  if (setting === undefined) {
    throw new Error(`There is no setting called ${key}.`);
  }
  return setting;
}

export const settingsOf = (keys: readonly PreferenceKey[]): readonly SettingDefinition[] => keys.map(settingOf);

export type SettingsPageId = 'typography' | 'theme' | 'navbar' | 'sidebar' | 'layout';

/** A personal screen: what it is called in a sentence ("Your typography settings were reset."), and the settings it holds. */
export interface SettingsPage {
  readonly id: SettingsPageId;
  readonly noun: string;
  readonly keys: readonly PreferenceKey[];
}

export const SETTINGS_PAGES: Readonly<Record<SettingsPageId, SettingsPage>> = {
  typography: { id: 'typography', noun: 'typography', keys: ['typography.family', 'typography.scale', 'typography.weight'] },
  theme: {
    id: 'theme',
    noun: 'appearance',
    keys: ['appearance.mode', 'appearance.density', 'appearance.effects', 'appearance.depth', 'appearance.primary', 'appearance.secondary', 'appearance.accent', 'appearance.background', 'appearance.text'],
  },
  navbar: { id: 'navbar', noun: 'navbar', keys: ['navbar.style', 'navbar.height', 'navbar.position'] },
  sidebar: { id: 'sidebar', noun: 'sidebar', keys: ['sidebar.state', 'sidebar.position', 'sidebar.style'] },
  layout: { id: 'layout', noun: 'layout', keys: ['layout.contentWidth', 'layout.radius', 'layout.cardStyle', 'layout.buttonStyle', 'layout.tableStyle', 'layout.iconSize', 'layout.fieldStyle'] },
};

/** A group of settings on the organization's screen. */
export interface SettingsGroup {
  readonly id: string;
  readonly heading: string;
  readonly description: string;
  readonly keys: readonly PreferenceKey[];
}

/** The organization's screen asks for every setting, in the order of the menus. */
export const SETTINGS_GROUPS: readonly SettingsGroup[] = [
  {
    id: 'theme',
    heading: 'Theme',
    description: 'The colour theme, the spacing and how many effects the interface uses.',
    keys: ['appearance.mode', 'appearance.density', 'appearance.effects', 'appearance.depth'],
  },
  {
    id: 'colours',
    heading: 'Colours',
    description: 'The five colours people can choose. A colour that cannot be read is never put on the page.',
    keys: ['appearance.primary', 'appearance.secondary', 'appearance.accent', 'appearance.background', 'appearance.text'],
  },
  { id: 'typography', heading: 'Typography', description: 'The font, its size and its weight.', keys: SETTINGS_PAGES.typography.keys },
  { id: 'navbar', heading: 'Navbar', description: 'The bar along the top of every page.', keys: SETTINGS_PAGES.navbar.keys },
  { id: 'sidebar', heading: 'Sidebar', description: 'The main menu.', keys: SETTINGS_PAGES.sidebar.keys },
  { id: 'layout', heading: 'Layout', description: 'The width of a page, and the look of its cards, buttons, tables and fields.', keys: SETTINGS_PAGES.layout.keys },
];

/** The settings a theme may hold: the colour theme, the depth, the effects level and the five colours. */
export const THEME_KEYS: readonly PreferenceKey[] = [
  'appearance.mode',
  'appearance.depth',
  'appearance.effects',
  'appearance.primary',
  'appearance.secondary',
  'appearance.accent',
  'appearance.background',
  'appearance.text',
];
