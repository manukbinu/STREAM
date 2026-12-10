import { PREFERENCE_KEYS, type PreferenceKey, type PreferenceValues } from '@erp/core';
import { DEFAULT_APPEARANCE, parseAppearance, type AppearancePatch, type AppearanceSettings } from '@erp/theme';

/**
 * A person's saved preferences as the interface's appearance. A key that is missing, or a value this version of the page does not
 * understand, is the default: the engine's own parser decides, so the server and the browser can never disagree about what is valid.
 */
export function appearanceFromPreferences(values: PreferenceValues): AppearanceSettings {
  return parseAppearance({
    version: 1,
    mode: values['appearance.mode'],
    density: values['appearance.density'],
    effects: values['appearance.effects'],
    depth: values['appearance.depth'],
    textScale: values['typography.scale'],
    fontFamily: values['typography.family'],
    fontWeight: values['typography.weight'],
    seeds: {
      primary: values['appearance.primary'],
      secondary: values['appearance.secondary'],
      accent: values['appearance.accent'],
      background: values['appearance.background'],
      text: values['appearance.text'],
    },
    layout: {
      contentWidth: values['layout.contentWidth'],
      radius: values['layout.radius'],
      cardStyle: values['layout.cardStyle'],
      buttonStyle: values['layout.buttonStyle'],
      tableStyle: values['layout.tableStyle'],
      iconSize: values['layout.iconSize'],
      fieldStyle: values['layout.fieldStyle'],
    },
    navbar: { style: values['navbar.style'], height: values['navbar.height'], position: values['navbar.position'] },
    sidebar: { state: values['sidebar.state'], position: values['sidebar.position'], style: values['sidebar.style'] },
  });
}

/** The appearance as preferences to save: every choice is explicit, except a colour that was never chosen. */
export function preferencesFromAppearance(settings: AppearanceSettings): PreferenceValues {
  const { seeds, layout, navbar, sidebar } = settings;
  return {
    'appearance.mode': settings.mode,
    'appearance.density': settings.density,
    'appearance.effects': settings.effects,
    'appearance.depth': settings.depth,
    'typography.family': settings.fontFamily,
    'typography.scale': settings.textScale,
    'typography.weight': settings.fontWeight,
    'navbar.style': navbar.style,
    'navbar.height': navbar.height,
    'navbar.position': navbar.position,
    'sidebar.state': sidebar.state,
    'sidebar.position': sidebar.position,
    'sidebar.style': sidebar.style,
    'layout.contentWidth': layout.contentWidth,
    'layout.radius': layout.radius,
    'layout.cardStyle': layout.cardStyle,
    'layout.buttonStyle': layout.buttonStyle,
    'layout.tableStyle': layout.tableStyle,
    'layout.iconSize': layout.iconSize,
    'layout.fieldStyle': layout.fieldStyle,
    // A colour nobody chose is not saved: the organization's, or the built-in one, applies.
    ...(seeds.primary === null ? {} : { 'appearance.primary': seeds.primary }),
    ...(seeds.secondary === null ? {} : { 'appearance.secondary': seeds.secondary }),
    ...(seeds.accent === null ? {} : { 'appearance.accent': seeds.accent }),
    ...(seeds.background === null ? {} : { 'appearance.background': seeds.background }),
    ...(seeds.text === null ? {} : { 'appearance.text': seeds.text }),
  };
}

/** The three layers a person's appearance is made of, besides the application's own defaults. */
export interface AppearanceLayers {
  /** What the organization set as the default of a setting. */
  readonly defaults: PreferenceValues;
  /** The settings the organization has locked. */
  readonly locked: ReadonlySet<PreferenceKey>;
  /** What the person chose and saved. */
  readonly own: PreferenceValues;
}

/**
 * What applies to a person: the organization's default, then their own choice; a locked setting is the organization's whatever the person chose. A key
 * with neither is not there, and the application's own default (for a colour, the built-in one) applies. It is the rule the server holds
 * (`AppearanceResolver`: the application's default, then the organization's, then the person's own; a lock wins), so that the page, once it has saved, shows
 * what the server will say the next time.
 */
export function effectivePreferences(layers: AppearanceLayers): PreferenceValues {
  const effective: Partial<Record<PreferenceKey, string>> = {};
  for (const key of PREFERENCE_KEYS) {
    const value = layers.locked.has(key) ? layers.defaults[key] : (layers.own[key] ?? layers.defaults[key]);
    if (value !== undefined) {
      effective[key] = value;
    }
  }
  return effective;
}

/** What a setting is when the person has chosen nothing of their own: the organization's default, else the application's (a colour: none). */
export function baseOf(key: PreferenceKey, defaults: PreferenceValues): string | undefined {
  return defaults[key] ?? preferencesFromAppearance(DEFAULT_APPEARANCE)[key];
}

/**
 * What to keep of the person's own choices when they save, which is the whole set (the server replaces it): what they had, with what they changed on
 * this screen. Only what they changed becomes a choice of their own, and a change back to what applies anyway (the organization's default, or the
 * application's) takes the choice away, so that the person goes on following the organization's defaults for everything they have not decided. (Saving
 * every setting as chosen would pin the whole interface to what it was the day they first pressed Save, and the organization's defaults would never
 * reach them.) A locked setting is never in it: the server refuses a choice for one, and what the person saved before it was locked is forgotten.
 */
export function ownChoices(change: {
  /** The appearance on screen now. */
  readonly now: AppearanceSettings;
  /** The appearance the server shows the person: what `now` is measured against. */
  readonly saved: AppearanceSettings;
  readonly layers: AppearanceLayers;
}): PreferenceValues {
  const now = preferencesFromAppearance(change.now);
  const before = preferencesFromAppearance(change.saved);
  const { defaults, locked, own } = change.layers;
  const kept: Partial<Record<PreferenceKey, string>> = {};

  for (const key of PREFERENCE_KEYS) {
    if (locked.has(key)) {
      continue;
    }

    const value = now[key];
    if (value === before[key]) {
      const had = own[key];
      if (had !== undefined) {
        kept[key] = had;
      }
    } else if (value !== undefined && value !== baseOf(key, defaults)) {
      kept[key] = value;
    }
  }
  return kept;
}

/** The settings with one of them set (`null` for a colour: none chosen). The engine's own parser decides what a value means, so a value it does not know is the default. */
export function withPreference(settings: AppearanceSettings, key: PreferenceKey, value: string | null): AppearanceSettings {
  const preferences: Partial<Record<PreferenceKey, string>> = { ...preferencesFromAppearance(settings) };
  if (value === null) {
    delete preferences[key];
  } else {
    preferences[key] = value;
  }
  return appearanceFromPreferences(preferences);
}

/** Every setting as a change for the engine's `patch`, which is a preview (a load, `replace`, would put other colours in place of ones that cannot be read). */
export function patchOf(settings: AppearanceSettings): AppearancePatch {
  return {
    mode: settings.mode,
    density: settings.density,
    effects: settings.effects,
    depth: settings.depth,
    textScale: settings.textScale,
    fontFamily: settings.fontFamily,
    fontWeight: settings.fontWeight,
    seeds: settings.seeds,
    layout: settings.layout,
    navbar: settings.navbar,
    sidebar: settings.sidebar,
  };
}
