import type { PreferenceValues } from '@erp/core';
import { parseAppearance, type AppearanceSettings } from '@erp/theme';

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
    textScale: values['typography.scale'],
    seeds: { primary: values['appearance.primary'] ?? null },
  });
}

/** The appearance as preferences to save: every choice is explicit, except a brand colour that was never chosen. */
export function preferencesFromAppearance(settings: AppearanceSettings): PreferenceValues {
  return {
    'appearance.mode': settings.mode,
    'appearance.density': settings.density,
    'appearance.effects': settings.effects,
    'typography.scale': settings.textScale,
    ...(settings.seeds.primary === null ? {} : { 'appearance.primary': settings.seeds.primary }),
  };
}
