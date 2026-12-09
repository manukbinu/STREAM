import { DEFAULT_APPEARANCE } from '@erp/theme';
import { appearanceFromPreferences, preferencesFromAppearance } from './appearance-preferences';

describe('appearance preferences', () => {
  it('turns what is saved into the appearance', () => {
    const settings = appearanceFromPreferences({
      'appearance.mode': 'dark',
      'appearance.density': 'compact',
      'appearance.effects': 'reduced',
      'appearance.primary': '#7c3aed',
      'typography.scale': 'large',
    });

    expect(settings).toEqual({ version: 1, mode: 'dark', density: 'compact', effects: 'reduced', textScale: 'large', seeds: { primary: '#7c3aed' } });
  });

  it('is the defaults when nothing is saved', () => {
    expect(appearanceFromPreferences({})).toEqual(DEFAULT_APPEARANCE);
  });

  it('replaces only what it does not understand', () => {
    const settings = appearanceFromPreferences({ 'appearance.mode': 'dark', 'appearance.effects': 'glittery', 'appearance.primary': 'not a colour' });

    expect(settings).toEqual({ ...DEFAULT_APPEARANCE, mode: 'dark' });
  });

  it('turns the appearance into everything to save, leaving out a brand colour nobody chose', () => {
    expect(preferencesFromAppearance(DEFAULT_APPEARANCE)).toEqual({
      'appearance.mode': 'system',
      'appearance.density': 'comfortable',
      'appearance.effects': 'full',
      'typography.scale': 'default',
    });
    expect(preferencesFromAppearance({ ...DEFAULT_APPEARANCE, seeds: { primary: '#0d9488' } })['appearance.primary']).toBe('#0d9488');
  });

  it('round-trips', () => {
    const settings = { ...DEFAULT_APPEARANCE, mode: 'light' as const, textScale: 'larger' as const, seeds: { primary: '#e11d48' } };

    expect(appearanceFromPreferences(preferencesFromAppearance(settings))).toEqual(settings);
  });
});
