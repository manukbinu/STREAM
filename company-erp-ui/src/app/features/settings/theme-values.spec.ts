import type { PreferenceKey } from '@erp/core';
import { DEFAULT_APPEARANCE, patchAppearance } from '@erp/theme';
import { THEME_KEYS } from './appearance-settings';
import type { SettingsTheme } from './settings-models';
import { swatchesOf, themeApplication, themeValuesOf } from './theme-values';

const theme = (values: Record<string, string>): SettingsTheme => ({ id: 1, name: 'Ocean', scope: 'personal', values, version: 1 });

describe('what a theme keeps of an appearance', () => {
  it('is the colour theme, the depth and the effects, and no colour when none was chosen', () => {
    expect(themeValuesOf(DEFAULT_APPEARANCE)).toEqual({ 'appearance.mode': 'system', 'appearance.depth': 'default', 'appearance.effects': 'full' });
  });

  it('is the colours that were chosen, too, and nothing else of the appearance', () => {
    const settings = patchAppearance(DEFAULT_APPEARANCE, {
      mode: 'dark',
      depth: 'strong',
      effects: 'reduced',
      density: 'compact',
      textScale: 'large',
      layout: { radius: 'round' },
      seeds: { primary: '#0d9488', background: '#0f1626', text: '#e8eef7' },
    });

    const values = themeValuesOf(settings);

    expect(values).toEqual({
      'appearance.mode': 'dark',
      'appearance.depth': 'strong',
      'appearance.effects': 'reduced',
      'appearance.primary': '#0d9488',
      'appearance.background': '#0f1626',
      'appearance.text': '#e8eef7',
    });
    expect(Object.keys(values).every((key) => THEME_KEYS.includes(key as PreferenceKey))).toBe(true);
  });
});

describe('what applying a theme does', () => {
  const none = () => null;
  const free = () => false;

  it('sets every setting a theme may hold, as the theme says', () => {
    const { changes, kept } = themeApplication(theme({ 'appearance.mode': 'dark', 'appearance.depth': 'subtle', 'appearance.effects': 'off', 'appearance.primary': '#0d9488' }), none, free);

    expect(changes).toMatchObject({ 'appearance.mode': 'dark', 'appearance.depth': 'subtle', 'appearance.effects': 'off', 'appearance.primary': '#0d9488' });
    expect(kept).toEqual([]);
  });

  it('puts back to nothing a colour the theme does not have, so that the look is the theme\'s and not a mix', () => {
    const { changes } = themeApplication(theme({ 'appearance.mode': 'dark', 'appearance.primary': '#0d9488' }), none, free);

    expect(changes['appearance.secondary']).toBeNull();
    expect(changes['appearance.accent']).toBeNull();
    expect(changes['appearance.background']).toBeNull();
    expect(changes['appearance.text']).toBeNull();
    expect(Object.keys(changes).sort()).toEqual([...THEME_KEYS].sort());
  });

  it('puts back to what the organization chose a colour the theme does not have', () => {
    const base = (key: PreferenceKey) => (key === 'appearance.accent' ? '#facc15' : key === 'appearance.depth' ? 'default' : null);

    const { changes } = themeApplication(theme({ 'appearance.mode': 'light' }), base, free);

    expect(changes['appearance.accent']).toBe('#facc15');
    expect(changes['appearance.depth']).toBe('default');
  });

  it('leaves alone what the organization has set for everybody, and says which of the theme\'s settings that was', () => {
    const locked = (key: PreferenceKey) => key === 'appearance.mode' || key === 'appearance.secondary';

    const { changes, kept } = themeApplication(theme({ 'appearance.mode': 'dark', 'appearance.depth': 'strong' }), none, locked);

    expect(changes).not.toHaveProperty(['appearance.mode']);
    expect(changes).not.toHaveProperty(['appearance.secondary']);
    expect(changes['appearance.depth']).toBe('strong');
    expect(kept).toEqual(['appearance.mode']);
  });
});

describe('the swatches of a theme', () => {
  it('are its colours, in order', () => {
    expect(swatchesOf(theme({ 'appearance.text': '#111827', 'appearance.primary': '#0d9488', 'appearance.mode': 'dark', 'appearance.background': '#F4EFE6' }))).toEqual(['#0d9488', '#F4EFE6', '#111827']);
  });

  it('are only colours, and none for a theme with none', () => {
    expect(swatchesOf(theme({ 'appearance.primary': 'url(x)', 'appearance.accent': 'red' }))).toEqual([]);
    expect(swatchesOf(theme({ 'appearance.mode': 'dark' }))).toEqual([]);
  });
});
