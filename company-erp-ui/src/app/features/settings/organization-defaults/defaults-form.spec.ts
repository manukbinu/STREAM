import { SETTINGS } from '../appearance-settings';
import type { OrganizationDefaults } from '../settings-models';
import { EMPTY_FORM, defaultsOf, formOf, placeErrors, policyOf, samePolicy } from './defaults-form';

const POLICY: OrganizationDefaults = {
  'appearance.mode': { value: 'dark', locked: true },
  'layout.radius': { value: null, locked: true },
  'navbar.height': { value: 'tall', locked: false },
};

describe('the form of the organization\'s defaults', () => {
  it('is what the organization says, setting by setting', () => {
    const form = formOf(POLICY);

    expect(form.values).toEqual({ 'appearance.mode': 'dark', 'layout.radius': null, 'navbar.height': 'tall' });
    expect([...form.locked].sort()).toEqual(['appearance.mode', 'layout.radius']);
  });

  it('is empty when the organization says nothing', () => {
    expect(formOf({})).toEqual({ values: {}, locked: new Set() });
    expect(policyOf(EMPTY_FORM)).toEqual({});
  });

  it('is sent as what it holds, and nothing for a setting with neither a default nor a lock', () => {
    const form = { values: { 'appearance.mode': 'dark', 'layout.radius': null, 'navbar.height': 'tall', 'navbar.style': null }, locked: new Set(['appearance.mode', 'layout.radius'] as const) };

    expect(policyOf(form)).toEqual(POLICY);
  });

  it('sends a lock with no default, which says everybody has the application\'s own', () => {
    expect(policyOf({ values: {}, locked: new Set(['layout.iconSize']) })).toEqual({ 'layout.iconSize': { value: null, locked: true } });
  });

  it('never sends a lock on what cannot be locked: the text size and the effects level', () => {
    const form = { values: { 'typography.scale': 'large', 'appearance.effects': 'reduced' }, locked: new Set(['typography.scale', 'appearance.effects'] as const) };

    expect(policyOf(form)).toEqual({ 'typography.scale': { value: 'large', locked: false }, 'appearance.effects': { value: 'reduced', locked: false } });
    expect(SETTINGS.filter((setting) => !setting.lockable).map((setting) => setting.key)).toEqual(['appearance.effects', 'typography.scale']);
  });

  it('is the same policy when it says the same, whatever the order', () => {
    expect(samePolicy(POLICY, { 'navbar.height': { value: 'tall', locked: false }, 'layout.radius': { value: null, locked: true }, 'appearance.mode': { value: 'dark', locked: true } })).toBe(true);
    expect(samePolicy({}, {})).toBe(true);
  });

  it('is another policy when a default, a lock or a setting is not the same', () => {
    expect(samePolicy(POLICY, { ...POLICY, 'navbar.height': { value: 'compact', locked: false } })).toBe(false);
    expect(samePolicy(POLICY, { ...POLICY, 'navbar.height': { value: 'tall', locked: true } })).toBe(false);
    expect(samePolicy(POLICY, { 'appearance.mode': POLICY['appearance.mode'] ?? { value: null, locked: false } })).toBe(false);
    expect(samePolicy({}, POLICY)).toBe(false);
  });

  it('holds the defaults as the person\'s own preferences would, which is how the engine reads them', () => {
    expect(defaultsOf(formOf(POLICY))).toEqual({ 'appearance.mode': 'dark', 'navbar.height': 'tall' });
  });

  it('puts the server\'s words on the setting they are about, and keeps the rest to say apart', () => {
    const placed = placeErrors({
      'settings.layout.radius': ['Choose sharp, default or round.'],
      'Settings.Appearance.Primary': ['Use a colour such as #2563eb.'],
      settings: ['Send the settings as an object.'],
      'settings.layout.sparkle': ['Not a setting.'],
    });

    expect(placed.byKey).toEqual({ 'layout.radius': ['Choose sharp, default or round.'], 'appearance.primary': ['Use a colour such as #2563eb.'] });
    expect(placed.unplaced).toEqual(['Send the settings as an object.', 'Not a setting.']);
  });
});
