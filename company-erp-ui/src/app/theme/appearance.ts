import { parseHex, toHex } from './color';
import { NO_SEEDS, SEED_ROLES, SEED_VARIABLE_NAMES, familyOf, paletteVariables, type Seeds, type ThemeName } from './palette';

// The appearance settings: the one small, versioned object that describes how the interface looks. It holds every setting of the Settings
// module (docs/adr/0034): the theme mode, the density, the effects level and depth, the five seed colours, the typography, the layout (width,
// corners, card, button, table, icons and field styles) and the options of the navbar and the sidebar. Organization defaults and locks layer over
// it on the server; the person's own choice is always the last layer.
//
// What is stored in the browser is a cache of this object for the next page load, never an authority: the server owns the real preferences. The
// boot script (public/theme-boot.js) reads the same shape, which tools/theme-boot.test.mjs proves.

export { SEED_VARIABLE_NAMES };

/** The localStorage key. public/theme-boot.js uses the same literal. */
export const APPEARANCE_STORAGE_KEY = 'erp.appearance';
export const APPEARANCE_VERSION = 1;

/** The attributes the engine sets on <html>; the tokens select on them. */
export const THEME_ATTRIBUTE = 'data-theme';
export const DENSITY_ATTRIBUTE = 'data-density';
export const EFFECTS_ATTRIBUTE = 'data-effects';

export const THEME_MODES = ['light', 'dark', 'system'] as const;
export type ThemeMode = (typeof THEME_MODES)[number];
/** What is actually shown: `system` resolved against the operating system. */
export type ResolvedTheme = ThemeName;

export const DENSITIES = ['comfortable', 'compact'] as const;
export type Density = (typeof DENSITIES)[number];

/**
 * How much depth, blur and translucency the interface uses (docs/adr/0014): `full` is the identity as designed, `reduced` is
 * calmer, `off` is opaque surfaces with plain borders. The operating system's own requests (reduced transparency, more contrast,
 * forced colours) override it in CSS, whatever is chosen here.
 */
export const EFFECT_LEVELS = ['full', 'reduced', 'off'] as const;
export type EffectsLevel = (typeof EFFECT_LEVELS)[number];

/** How deep the neumorphic shadows are: a multiplier of the level's own depth, so `off` stays flat whatever is chosen. */
export const DEPTH_LEVELS = ['subtle', 'default', 'strong'] as const;
export type DepthLevel = (typeof DEPTH_LEVELS)[number];

/**
 * How large the text is, for the whole interface: every size is in rem, so one number scales them all (docs/ui-library.md). The names
 * are the ones the server stores (`typography.scale`); the number is `--erp-text-scale`, which multiplies the browser's own font size,
 * so a person's browser setting and zoom still apply on top.
 */
export const TEXT_SCALES = ['small', 'default', 'large', 'larger'] as const;
export type TextScale = (typeof TEXT_SCALES)[number];

export const TEXT_SCALE_VALUES: Readonly<Record<TextScale, number>> = { small: 0.875, default: 1, large: 1.125, larger: 1.25 };

/** The custom property the engine writes on <html> for the text size. */
export const TEXT_SCALE_VARIABLE = '--erp-text-scale';

/** The fonts the interface can be set in: the system's own, or one of five bundled variable fonts that are loaded only when one is chosen. */
export const FONT_FAMILIES = ['system', 'inter', 'source-sans-3', 'noto-sans', 'open-sans', 'nunito-sans'] as const;
export type FontFamily = (typeof FONT_FAMILIES)[number];

export interface FontFace {
  /** What the person reads in the list of fonts. */
  readonly name: string;
  /** The `font-family` of the family's own face, for showing a name in it; `null` for the system font. */
  readonly face: string | null;
  /** The stylesheet that brings the family's files in, a lazy global style of angular.json (`font-<id>`); `null` for the system font. */
  readonly stylesheet: string | null;
}

/** Every family, with what it takes to show it. tools/theme-fonts.test.mjs proves the table, angular.json and the tokens agree. */
export const FONT_FACES: Readonly<Record<FontFamily, FontFace>> = {
  system: { name: 'System font', face: null, stylesheet: null },
  inter: { name: 'Inter', face: 'Inter Variable', stylesheet: 'font-inter.css' },
  'source-sans-3': { name: 'Source Sans 3', face: 'Source Sans 3 Variable', stylesheet: 'font-source-sans-3.css' },
  'noto-sans': { name: 'Noto Sans', face: 'Noto Sans Variable', stylesheet: 'font-noto-sans.css' },
  'open-sans': { name: 'Open Sans', face: 'Open Sans Variable', stylesheet: 'font-open-sans.css' },
  'nunito-sans': { name: 'Nunito Sans', face: 'Nunito Sans Variable', stylesheet: 'font-nunito-sans.css' },
};

/** The weight of body text. The headings and labels step up with it. */
export const FONT_WEIGHTS = ['regular', 'medium'] as const;
export type FontWeight = (typeof FONT_WEIGHTS)[number];

export const CONTENT_WIDTHS = ['narrow', 'default', 'wide', 'full'] as const;
export type ContentWidth = (typeof CONTENT_WIDTHS)[number];

export const RADIUS_SCALES = ['sharp', 'default', 'round'] as const;
export type RadiusScale = (typeof RADIUS_SCALES)[number];

/** Cards and buttons are raised ("press me", with depth) or flat (a surface and a hairline). */
export const SURFACE_STYLES = ['raised', 'flat'] as const;
export type SurfaceStyle = (typeof SURFACE_STYLES)[number];

export const TABLE_STYLES = ['plain', 'striped'] as const;
export type TableStyle = (typeof TABLE_STYLES)[number];

export const ICON_SCALES = ['small', 'default', 'large'] as const;
export type IconScale = (typeof ICON_SCALES)[number];

export const FIELD_STYLES = ['inset', 'outlined'] as const;
export type FieldStyle = (typeof FIELD_STYLES)[number];

/** The navbar and the sidebar are glass layers or solid surfaces. */
export const BAR_STYLES = ['glass', 'solid'] as const;
export type BarStyle = (typeof BAR_STYLES)[number];

export const NAVBAR_HEIGHTS = ['compact', 'default', 'tall'] as const;
export type NavbarHeight = (typeof NAVBAR_HEIGHTS)[number];

/** `fixed` keeps the top bar in view; `scrolling` lets it scroll away with the page. */
export const NAVBAR_POSITIONS = ['fixed', 'scrolling'] as const;
export type NavbarPosition = (typeof NAVBAR_POSITIONS)[number];

/** `expanded` beside the page; `collapsed` an icon rail with tooltips; `overlay` hidden until opened, on any width, as on a phone. */
export const SIDEBAR_STATES = ['expanded', 'collapsed', 'overlay'] as const;
export type SidebarState = (typeof SIDEBAR_STATES)[number];

/** `start` is the left in a left-to-right language and the right in a right-to-left one. */
export const SIDEBAR_POSITIONS = ['start', 'end'] as const;
export type SidebarPosition = (typeof SIDEBAR_POSITIONS)[number];

export interface LayoutSettings {
  readonly contentWidth: ContentWidth;
  readonly radius: RadiusScale;
  readonly cardStyle: SurfaceStyle;
  readonly buttonStyle: SurfaceStyle;
  readonly tableStyle: TableStyle;
  readonly iconSize: IconScale;
  readonly fieldStyle: FieldStyle;
}

export interface NavbarSettings {
  readonly style: BarStyle;
  readonly height: NavbarHeight;
  readonly position: NavbarPosition;
}

export interface SidebarSettings {
  readonly state: SidebarState;
  readonly position: SidebarPosition;
  readonly style: BarStyle;
}

export interface AppearanceSettings {
  readonly version: typeof APPEARANCE_VERSION;
  readonly mode: ThemeMode;
  readonly density: Density;
  readonly effects: EffectsLevel;
  readonly depth: DepthLevel;
  readonly textScale: TextScale;
  readonly fontFamily: FontFamily;
  readonly fontWeight: FontWeight;
  /** User-chosen colours as `#rrggbb`; `null` keeps the built-in colour. Status colours cannot be chosen. */
  readonly seeds: Seeds;
  readonly layout: LayoutSettings;
  readonly navbar: NavbarSettings;
  readonly sidebar: SidebarSettings;
}

export const DEFAULT_LAYOUT: LayoutSettings = {
  contentWidth: 'default',
  radius: 'default',
  cardStyle: 'raised',
  buttonStyle: 'raised',
  tableStyle: 'plain',
  iconSize: 'default',
  fieldStyle: 'inset',
};

export const DEFAULT_NAVBAR: NavbarSettings = { style: 'glass', height: 'default', position: 'fixed' };
export const DEFAULT_SIDEBAR: SidebarSettings = { state: 'expanded', position: 'start', style: 'glass' };

export const DEFAULT_APPEARANCE: AppearanceSettings = {
  version: APPEARANCE_VERSION,
  // Light until the person chooses: the device's own setting counts only when they choose to follow it ("Match my device").
  mode: 'light',
  density: 'comfortable',
  effects: 'full',
  depth: 'default',
  textScale: 'default',
  fontFamily: 'system',
  fontWeight: 'regular',
  seeds: NO_SEEDS,
  layout: DEFAULT_LAYOUT,
  navbar: DEFAULT_NAVBAR,
  sidebar: DEFAULT_SIDEBAR,
};

/** A change to the settings: every group may be given in part. */
export interface AppearancePatch {
  readonly mode?: ThemeMode;
  readonly density?: Density;
  readonly effects?: EffectsLevel;
  readonly depth?: DepthLevel;
  readonly textScale?: TextScale;
  readonly fontFamily?: FontFamily;
  readonly fontWeight?: FontWeight;
  readonly seeds?: Partial<Seeds>;
  readonly layout?: Partial<LayoutSettings>;
  readonly navbar?: Partial<NavbarSettings>;
  readonly sidebar?: Partial<SidebarSettings>;
}

/** Applies a patch to settings, group by group. Nothing is validated here: `parseAppearance` is the way in for what is not trusted. */
export function patchAppearance(settings: AppearanceSettings, patch: AppearancePatch): AppearanceSettings {
  const { seeds, layout, navbar, sidebar, ...flat } = patch;
  return {
    ...settings,
    ...flat,
    seeds: seeds === undefined ? settings.seeds : { ...settings.seeds, ...seeds },
    layout: layout === undefined ? settings.layout : { ...settings.layout, ...layout },
    navbar: navbar === undefined ? settings.navbar : { ...settings.navbar, ...navbar },
    sidebar: sidebar === undefined ? settings.sidebar : { ...settings.sidebar, ...sidebar },
  };
}

/** Normalises a user-supplied colour to `#rrggbb`, or `null` if it is not a hex colour. */
export function normalizeSeed(value: unknown): string | null {
  const rgb = typeof value === 'string' ? parseHex(value) : null;
  return rgb ? toHex(rgb) : null;
}

function oneOf<T extends string>(allowed: readonly T[], value: unknown, fallback: T): T {
  return allowed.includes(value as T) ? (value as T) : fallback;
}

function record(value: unknown): Readonly<Record<string, unknown>> {
  return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {};
}

/**
 * Reads settings from untrusted input (storage, a server response). It never throws: a field it does not understand falls back
 * to its default, and a different version is ignored altogether until a migration for it exists. A field that an older release
 * did not have is the default too, so what was saved by one release still applies in the next.
 */
export function parseAppearance(value: unknown): AppearanceSettings {
  if (typeof value !== 'object' || value === null || (value as { version?: unknown }).version !== APPEARANCE_VERSION) {
    return DEFAULT_APPEARANCE;
  }

  const input = value as Record<string, unknown>;
  const seeds = record(input['seeds']);
  const layout = record(input['layout']);
  const navbar = record(input['navbar']);
  const sidebar = record(input['sidebar']);

  return {
    version: APPEARANCE_VERSION,
    mode: oneOf(THEME_MODES, input['mode'], DEFAULT_APPEARANCE.mode),
    density: oneOf(DENSITIES, input['density'], DEFAULT_APPEARANCE.density),
    effects: oneOf(EFFECT_LEVELS, input['effects'], DEFAULT_APPEARANCE.effects),
    depth: oneOf(DEPTH_LEVELS, input['depth'], DEFAULT_APPEARANCE.depth),
    textScale: oneOf(TEXT_SCALES, input['textScale'], DEFAULT_APPEARANCE.textScale),
    fontFamily: oneOf(FONT_FAMILIES, input['fontFamily'], DEFAULT_APPEARANCE.fontFamily),
    fontWeight: oneOf(FONT_WEIGHTS, input['fontWeight'], DEFAULT_APPEARANCE.fontWeight),
    seeds: {
      primary: normalizeSeed(seeds['primary']),
      secondary: normalizeSeed(seeds['secondary']),
      accent: normalizeSeed(seeds['accent']),
      background: normalizeSeed(seeds['background']),
      text: normalizeSeed(seeds['text']),
    },
    layout: {
      contentWidth: oneOf(CONTENT_WIDTHS, layout['contentWidth'], DEFAULT_LAYOUT.contentWidth),
      radius: oneOf(RADIUS_SCALES, layout['radius'], DEFAULT_LAYOUT.radius),
      cardStyle: oneOf(SURFACE_STYLES, layout['cardStyle'], DEFAULT_LAYOUT.cardStyle),
      buttonStyle: oneOf(SURFACE_STYLES, layout['buttonStyle'], DEFAULT_LAYOUT.buttonStyle),
      tableStyle: oneOf(TABLE_STYLES, layout['tableStyle'], DEFAULT_LAYOUT.tableStyle),
      iconSize: oneOf(ICON_SCALES, layout['iconSize'], DEFAULT_LAYOUT.iconSize),
      fieldStyle: oneOf(FIELD_STYLES, layout['fieldStyle'], DEFAULT_LAYOUT.fieldStyle),
    },
    navbar: {
      style: oneOf(BAR_STYLES, navbar['style'], DEFAULT_NAVBAR.style),
      height: oneOf(NAVBAR_HEIGHTS, navbar['height'], DEFAULT_NAVBAR.height),
      position: oneOf(NAVBAR_POSITIONS, navbar['position'], DEFAULT_NAVBAR.position),
    },
    sidebar: {
      state: oneOf(SIDEBAR_STATES, sidebar['state'], DEFAULT_SIDEBAR.state),
      position: oneOf(SIDEBAR_POSITIONS, sidebar['position'], DEFAULT_SIDEBAR.position),
      style: oneOf(BAR_STYLES, sidebar['style'], DEFAULT_SIDEBAR.style),
    },
  };
}

/** The settings as the list of their values, in a fixed order: two appearances are the same when these lists are. */
function signature(settings: AppearanceSettings): readonly (string | null)[] {
  const { layout, navbar, sidebar, seeds } = settings;
  return [
    settings.mode,
    settings.density,
    settings.effects,
    settings.depth,
    settings.textScale,
    settings.fontFamily,
    settings.fontWeight,
    ...SEED_ROLES.map((role) => seeds[role]),
    layout.contentWidth,
    layout.radius,
    layout.cardStyle,
    layout.buttonStyle,
    layout.tableStyle,
    layout.iconSize,
    layout.fieldStyle,
    navbar.style,
    navbar.height,
    navbar.position,
    sidebar.state,
    sidebar.position,
    sidebar.style,
  ];
}

/** Whether two appearances are the same in every setting. */
export function sameAppearance(a: AppearanceSettings, b: AppearanceSettings): boolean {
  if (a === b) {
    return true;
  }

  const right = signature(b);
  return signature(a).every((value, index) => value === right[index]);
}

/** The attributes (other than `data-theme`, which depends on the operating system) the engine sets on <html>, and the boot script with them. */
export function choiceAttributes(settings: AppearanceSettings): Readonly<Record<string, string>> {
  const { layout, navbar, sidebar } = settings;
  return {
    [DENSITY_ATTRIBUTE]: settings.density,
    [EFFECTS_ATTRIBUTE]: settings.effects,
    'data-depth': settings.depth,
    'data-font': settings.fontFamily,
    'data-weight': settings.fontWeight,
    'data-radius': layout.radius,
    'data-icon-size': layout.iconSize,
    'data-content-width': layout.contentWidth,
    'data-card-style': layout.cardStyle,
    'data-button-style': layout.buttonStyle,
    'data-table-style': layout.tableStyle,
    'data-field-style': layout.fieldStyle,
    'data-navbar-style': navbar.style,
    'data-navbar-height': navbar.height,
    'data-navbar-position': navbar.position,
    'data-sidebar-state': sidebar.state,
    'data-sidebar-position': sidebar.position,
    'data-sidebar-style': sidebar.style,
  };
}

/** The theme a set of settings shows: a page background of the person's own is a light or a dark page whatever the mode, else the mode. */
export function themeOf(settings: AppearanceSettings, systemPrefersDark: boolean): ResolvedTheme {
  const family = familyOf(settings.seeds);
  if (family !== null) {
    return family;
  }
  return settings.mode === 'system' ? (systemPrefersDark ? 'dark' : 'light') : settings.mode;
}

/**
 * The custom properties for the seed colours: the tones of every hue the person chose, and, for a page background of their own, its surfaces and
 * the tones of every hue on it. Empty when no colour is chosen.
 */
export function seedVariables(seeds: Seeds): Readonly<Record<string, string>> {
  return paletteVariables(seeds);
}

/**
 * The text stored in the browser: the settings plus `cache`, the derived variables, and `family`, the theme a page background of the person's
 * own belongs to, so the boot script can paint the right colours before Angular has started without repeating the colour maths.
 */
export function serializeAppearance(settings: AppearanceSettings): string {
  return JSON.stringify({ ...settings, family: familyOf(settings.seeds), cache: seedVariables(settings.seeds) });
}
