import type { PreferenceKey } from '@erp/core';
import { DEFAULT_APPEARANCE, patchAppearance } from '@erp/theme';
import {
  appearanceFromPreferences,
  baseOf,
  effectivePreferences,
  ownChoices,
  patchOf,
  preferencesFromAppearance,
  withPreference,
  type AppearanceLayers,
} from './appearance-preferences';

const EVERYTHING = patchAppearance(DEFAULT_APPEARANCE, {
  mode: 'dark',
  density: 'compact',
  effects: 'reduced',
  depth: 'strong',
  textScale: 'large',
  fontFamily: 'open-sans',
  fontWeight: 'medium',
  seeds: { primary: '#7c3aed', secondary: '#0d9488', accent: '#facc15', background: '#0a1a2f', text: '#e8eef7' },
  layout: { contentWidth: 'wide', radius: 'round', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'small', fieldStyle: 'outlined' },
  navbar: { style: 'solid', height: 'tall', position: 'scrolling' },
  sidebar: { state: 'collapsed', position: 'end', style: 'solid' },
});

describe('appearance preferences', () => {
  it('turns what is saved into the appearance, every setting of it', () => {
    const settings = appearanceFromPreferences({
      'appearance.mode': 'dark',
      'appearance.density': 'compact',
      'appearance.effects': 'reduced',
      'appearance.depth': 'strong',
      'appearance.primary': '#7c3aed',
      'appearance.secondary': '#0d9488',
      'appearance.accent': '#facc15',
      'appearance.background': '#0a1a2f',
      'appearance.text': '#e8eef7',
      'typography.family': 'open-sans',
      'typography.scale': 'large',
      'typography.weight': 'medium',
      'navbar.style': 'solid',
      'navbar.height': 'tall',
      'navbar.position': 'scrolling',
      'sidebar.state': 'collapsed',
      'sidebar.position': 'end',
      'sidebar.style': 'solid',
      'layout.contentWidth': 'wide',
      'layout.radius': 'round',
      'layout.cardStyle': 'flat',
      'layout.buttonStyle': 'flat',
      'layout.tableStyle': 'striped',
      'layout.iconSize': 'small',
      'layout.fieldStyle': 'outlined',
    });

    expect(settings).toEqual(EVERYTHING);
  });

  it('is the defaults when nothing is saved', () => {
    expect(appearanceFromPreferences({})).toEqual(DEFAULT_APPEARANCE);
  });

  it('replaces only what it does not understand', () => {
    const settings = appearanceFromPreferences({
      'appearance.mode': 'dark',
      'appearance.effects': 'glittery',
      'appearance.primary': 'not a colour',
      'layout.radius': 'round',
      'layout.cardStyle': 'glowing',
      'sidebar.state': 'floating',
    });

    expect(settings).toEqual({ ...DEFAULT_APPEARANCE, mode: 'dark', layout: { ...DEFAULT_APPEARANCE.layout, radius: 'round' } });
  });

  it('turns the appearance into everything to save, leaving out the colours nobody chose', () => {
    expect(preferencesFromAppearance(DEFAULT_APPEARANCE)).toEqual({
      'appearance.mode': 'system',
      'appearance.density': 'comfortable',
      'appearance.effects': 'full',
      'appearance.depth': 'default',
      'typography.family': 'system',
      'typography.scale': 'default',
      'typography.weight': 'regular',
      'navbar.style': 'glass',
      'navbar.height': 'default',
      'navbar.position': 'fixed',
      'sidebar.state': 'expanded',
      'sidebar.position': 'start',
      'sidebar.style': 'glass',
      'layout.contentWidth': 'default',
      'layout.radius': 'default',
      'layout.cardStyle': 'raised',
      'layout.buttonStyle': 'raised',
      'layout.tableStyle': 'plain',
      'layout.iconSize': 'default',
      'layout.fieldStyle': 'inset',
    });
    expect(preferencesFromAppearance(patchAppearance(DEFAULT_APPEARANCE, { seeds: { primary: '#0d9488' } }))['appearance.primary']).toBe('#0d9488');
  });

  it('saves a colour that was chosen, for each of the five', () => {
    const saved = preferencesFromAppearance(EVERYTHING);

    expect([saved['appearance.primary'], saved['appearance.secondary'], saved['appearance.accent'], saved['appearance.background'], saved['appearance.text']]).toEqual([
      '#7c3aed',
      '#0d9488',
      '#facc15',
      '#0a1a2f',
      '#e8eef7',
    ]);
  });

  it('round-trips, whatever is chosen', () => {
    expect(appearanceFromPreferences(preferencesFromAppearance(EVERYTHING))).toEqual(EVERYTHING);
    expect(appearanceFromPreferences(preferencesFromAppearance(DEFAULT_APPEARANCE))).toEqual(DEFAULT_APPEARANCE);
  });
});

const layers = (parts: Partial<{ defaults: Record<string, string>; locked: PreferenceKey[]; own: Record<string, string> }>): AppearanceLayers => ({
  defaults: parts.defaults ?? {},
  locked: new Set(parts.locked ?? []),
  own: parts.own ?? {},
});

describe('what applies to a person', () => {
  it('is the person\'s own choice, then the organization\'s default; nothing says the application\'s own default applies', () => {
    expect(effectivePreferences(layers({ defaults: { 'layout.radius': 'round', 'appearance.mode': 'dark' }, own: { 'appearance.mode': 'light', 'navbar.height': 'tall' } }))).toEqual({
      'layout.radius': 'round',
      'appearance.mode': 'light',
      'navbar.height': 'tall',
    });
    expect(effectivePreferences(layers({}))).toEqual({});
  });

  it('is the organization\'s, whatever the person chose, for a setting it has locked', () => {
    const effective = effectivePreferences(layers({ defaults: { 'appearance.mode': 'dark' }, locked: ['appearance.mode', 'layout.radius'], own: { 'appearance.mode': 'light', 'layout.radius': 'round' } }));

    expect(effective).toEqual({ 'appearance.mode': 'dark' });
  });

  it('is the application\'s own default for a locked setting the organization gave no value', () => {
    expect(effectivePreferences(layers({ locked: ['layout.radius'], own: { 'layout.radius': 'round' } }))).toEqual({});
  });

  it('ignores what the person chose for a setting that does not exist', () => {
    expect(effectivePreferences(layers({ own: { 'layout.sparkle': 'x', 'layout.radius': 'round' } }))).toEqual({ 'layout.radius': 'round' });
  });

  it('knows what a setting is when nothing of their own is chosen: the organization\'s default, else the application\'s, else none for a colour', () => {
    expect(baseOf('layout.radius', { 'layout.radius': 'round' })).toBe('round');
    expect(baseOf('layout.radius', {})).toBe('default');
    expect(baseOf('appearance.primary', {})).toBeUndefined();
    expect(baseOf('appearance.primary', { 'appearance.primary': '#0d9488' })).toBe('#0d9488');
  });
});

describe('what a save keeps of the person\'s own choices', () => {
  const change = (now: ReturnType<typeof patchAppearance>, saved = DEFAULT_APPEARANCE, parts: Parameters<typeof layers>[0] = {}) => ownChoices({ now, saved, layers: layers(parts) });

  it('is only what the person changed: the rest follows the organization\'s defaults', () => {
    const now = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', layout: { radius: 'round' } });

    expect(change(now)).toEqual({ 'appearance.mode': 'dark', 'layout.radius': 'round' });
  });

  it('keeps what the person had, and adds what they changed', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { textScale: 'large' });
    const now = patchAppearance(saved, { depth: 'strong' });

    expect(change(now, saved, { own: { 'typography.scale': 'large' } })).toEqual({ 'typography.scale': 'large', 'appearance.depth': 'strong' });
  });

  it('takes a choice away when the person changes it back to what applies anyway', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', seeds: { primary: '#7c3aed' } });
    const now = patchAppearance(saved, { mode: 'system', seeds: { primary: null } });

    expect(change(now, saved, { own: { 'appearance.mode': 'dark', 'appearance.primary': '#7c3aed' } })).toEqual({});
  });

  it('pins a choice that differs from the organization\'s default, even when it is the application\'s own', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark' });
    const now = patchAppearance(saved, { mode: 'system' });

    expect(change(now, saved, { defaults: { 'appearance.mode': 'dark' } })).toEqual({ 'appearance.mode': 'system' });
  });

  it('does not keep a change to what the organization already says', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', seeds: { primary: '#0d9488' } });
    const now = patchAppearance(saved, { layout: { radius: 'round' } });

    expect(change(now, saved, { defaults: { 'appearance.mode': 'dark', 'appearance.primary': '#0d9488', 'layout.radius': 'round' } })).toEqual({});
  });

  it('never keeps a setting the organization has locked, and forgets what was saved before it was', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark' });
    const now = patchAppearance(saved, { mode: 'light', layout: { radius: 'round' } });

    expect(change(now, saved, { locked: ['appearance.mode'], defaults: { 'appearance.mode': 'dark' }, own: { 'appearance.mode': 'light', 'typography.scale': 'large' } })).toEqual({
      'layout.radius': 'round',
      'typography.scale': 'large',
    });
  });

  it('is nothing at all when nothing is chosen', () => {
    expect(change(DEFAULT_APPEARANCE)).toEqual({});
  });

  it('takes a colour out of the choices when the person clears it and the organization chose none', () => {
    const saved = patchAppearance(DEFAULT_APPEARANCE, { seeds: { accent: '#facc15' } });

    expect(change(DEFAULT_APPEARANCE, saved, { own: { 'appearance.accent': '#facc15' } })).toEqual({});
  });
});

describe('a setting previewed', () => {
  it('is that setting changed, and nothing else', () => {
    const next = withPreference(DEFAULT_APPEARANCE, 'navbar.height', 'tall');

    expect(next).toEqual(patchAppearance(DEFAULT_APPEARANCE, { navbar: { height: 'tall' } }));
  });

  it('can be a colour, and none', () => {
    const coloured = withPreference(DEFAULT_APPEARANCE, 'appearance.accent', '#facc15');
    expect(coloured.seeds.accent).toBe('#facc15');
    expect(withPreference(coloured, 'appearance.accent', null).seeds.accent).toBeNull();
  });

  it('is the default for a value the engine does not know', () => {
    expect(withPreference(DEFAULT_APPEARANCE, 'layout.radius', 'wobbly')).toEqual(DEFAULT_APPEARANCE);
  });

  it('is every setting, as a change for the engine', () => {
    expect(patchAppearance(DEFAULT_APPEARANCE, patchOf(EVERYTHING))).toEqual(EVERYTHING);
  });
});
