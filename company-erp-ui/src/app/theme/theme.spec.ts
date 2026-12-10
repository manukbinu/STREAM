import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { APPEARANCE_STORAGE_KEY, DEFAULT_APPEARANCE, FONT_FACES, SEED_VARIABLE_NAMES, choiceAttributes, patchAppearance, serializeAppearance } from './appearance';
import { SURFACE, TEXT_SURFACE, deriveBrandTones, parseHex, type Rgb } from './color';
import { NO_SEEDS } from './palette';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from './theme';

/** What the engine writes for a brand colour's fill on the light surface: the seed, moved only as far as needed to stand out from it. */
const lightFill = (seed: string) => deriveBrandTones(parseHex(seed) as Rgb, SURFACE.light, TEXT_SURFACE.light).fill;

const PRIMARY_VARIABLES = SEED_VARIABLE_NAMES.filter((name) => name.startsWith('--erp-seed-primary-'));

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

/** A controllable stand-in for the operating system's colour-scheme preference. */
function fakeSystemTheme(initiallyDark: boolean) {
  const listeners = new Set<(event: MediaQueryListEvent) => void>();
  const query = {
    matches: initiallyDark,
    addEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.add(listener),
    removeEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.delete(listener),
  };
  Object.defineProperty(window, 'matchMedia', { configurable: true, writable: true, value: () => query });

  return {
    set(dark: boolean) {
      query.matches = dark;
      listeners.forEach((listener) => listener({ matches: dark } as MediaQueryListEvent));
    },
    get listeners() {
      return listeners.size;
    },
  };
}

describe('ThemeService', () => {
  const root = document.documentElement;
  let storage: MemoryStorage;

  const create = () => TestBed.inject(ThemeService);
  const theme = () => root.getAttribute('data-theme');
  const stored = () => JSON.parse(storage.value as string) as Record<string, unknown>;
  const fontLinks = () => [...document.head.querySelectorAll('link[data-erp-font]')].map((link) => link.getAttribute('data-erp-font'));

  beforeEach(() => {
    storage = new MemoryStorage();
    TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: storage }] });
  });

  afterEach(() => {
    for (const name of [...root.getAttributeNames()]) {
      root.removeAttribute(name);
    }
    SEED_VARIABLE_NAMES.forEach((name) => root.style.removeProperty(name));
    document.head.querySelectorAll('link[data-erp-font]').forEach((link) => link.remove());
    Reflect.deleteProperty(window, 'matchMedia');
  });

  describe('at start', () => {
    it('follows the operating system when nothing is saved: light', () => {
      fakeSystemTheme(false);
      const service = create();

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(service.resolvedTheme()).toBe('light');
      expect(theme()).toBe('light');
      expect(root.getAttribute('data-density')).toBe('comfortable');
      expect(root.getAttribute('data-effects')).toBe('full');
    });

    it('is light when nothing is saved, whatever the operating system prefers', () => {
      fakeSystemTheme(true);
      create();

      expect(theme()).toBe('light');
    });

    it('is light when the browser cannot say what the system prefers', () => {
      create();

      expect(theme()).toBe('light');
    });

    it('restores what was saved', () => {
      storage.value = serializeAppearance({
        ...DEFAULT_APPEARANCE,
        mode: 'dark',
        density: 'compact',
        effects: 'reduced',
        seeds: { ...NO_SEEDS, primary: '#0d9488' },
      });
      const service = create();

      expect(service.mode()).toBe('dark');
      expect(theme()).toBe('dark');
      expect(root.getAttribute('data-density')).toBe('compact');
      expect(root.getAttribute('data-effects')).toBe('reduced');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe(lightFill('#0d9488'));
    });

    it.each(['not json', '{"version":99}', '"dark"', 'null'])('ignores unusable saved data (%s)', (saved) => {
      storage.value = saved;

      expect(create().settings()).toEqual(DEFAULT_APPEARANCE);
    });

    it('writes every attribute of every choice, so the stylesheet always has one to read', () => {
      create();

      for (const [name, value] of Object.entries(choiceAttributes(DEFAULT_APPEARANCE))) {
        expect(root.getAttribute(name), name).toBe(value);
      }
    });
  });

  describe('mode', () => {
    it('applies and saves an explicit choice, whatever the system prefers', () => {
      fakeSystemTheme(false);
      const service = create();

      service.setMode('dark');

      expect(service.resolvedTheme()).toBe('dark');
      expect(theme()).toBe('dark');
      expect(stored()).toMatchObject({ version: 1, mode: 'dark' });

      service.setMode('light');
      expect(theme()).toBe('light');
    });

    it('keeps following the system while in system mode, live', () => {
      const system = fakeSystemTheme(false);
      create().setMode('system');
      expect(theme()).toBe('light');

      system.set(true);
      expect(theme()).toBe('dark');

      system.set(false);
      expect(theme()).toBe('light');
    });

    it('ignores the system once a mode is chosen', () => {
      const system = fakeSystemTheme(false);
      const service = create();
      service.setMode('light');

      system.set(true);

      expect(theme()).toBe('light');
      expect(service.resolvedTheme()).toBe('light');
    });

    it('stops listening to the system when the application is destroyed', () => {
      const system = fakeSystemTheme(false);
      create();
      expect(system.listeners).toBe(1);

      TestBed.resetTestingModule();

      expect(system.listeners).toBe(0);
    });
  });

  describe('density', () => {
    it('is applied and saved', () => {
      const service = create();

      service.setDensity('compact');

      expect(root.getAttribute('data-density')).toBe('compact');
      expect(stored()).toMatchObject({ density: 'compact' });
    });
  });

  describe('effects', () => {
    it('is applied and saved, for each level', () => {
      const service = create();

      for (const level of ['reduced', 'off', 'full'] as const) {
        service.setEffects(level);

        expect(service.effects()).toBe(level);
        expect(root.getAttribute('data-effects')).toBe(level);
        expect(stored()).toMatchObject({ effects: level });
      }
    });
  });

  describe('text size', () => {
    it('scales the whole interface by one number on the document, for each size, and saves it', () => {
      const service = create();

      for (const [scale, value] of [['small', '0.875'], ['large', '1.125'], ['larger', '1.25']] as const) {
        service.setTextScale(scale);

        expect(service.textScale()).toBe(scale);
        expect(root.style.getPropertyValue('--erp-text-scale')).toBe(value);
        expect(stored()).toMatchObject({ textScale: scale });
      }
    });

    it('adds nothing to the document at the default size, so the stylesheet default applies', () => {
      const service = create();
      service.setTextScale('large');

      service.setTextScale('default');

      expect(root.style.getPropertyValue('--erp-text-scale')).toBe('');
    });
  });

  describe('every other choice', () => {
    it.each([
      ['depth', 'data-depth', () => create().setDepth('strong'), 'strong'],
      ['font weight', 'data-weight', () => create().setFontWeight('medium'), 'medium'],
      ['content width', 'data-content-width', () => create().patch({ layout: { contentWidth: 'wide' } }), 'wide'],
      ['corner radius', 'data-radius', () => create().patch({ layout: { radius: 'round' } }), 'round'],
      ['card style', 'data-card-style', () => create().patch({ layout: { cardStyle: 'flat' } }), 'flat'],
      ['button style', 'data-button-style', () => create().patch({ layout: { buttonStyle: 'flat' } }), 'flat'],
      ['table style', 'data-table-style', () => create().patch({ layout: { tableStyle: 'striped' } }), 'striped'],
      ['icon size', 'data-icon-size', () => create().patch({ layout: { iconSize: 'large' } }), 'large'],
      ['field style', 'data-field-style', () => create().patch({ layout: { fieldStyle: 'outlined' } }), 'outlined'],
      ['navbar style', 'data-navbar-style', () => create().patch({ navbar: { style: 'solid' } }), 'solid'],
      ['navbar height', 'data-navbar-height', () => create().patch({ navbar: { height: 'tall' } }), 'tall'],
      ['navbar position', 'data-navbar-position', () => create().patch({ navbar: { position: 'scrolling' } }), 'scrolling'],
      ['sidebar state', 'data-sidebar-state', () => create().patch({ sidebar: { state: 'collapsed' } }), 'collapsed'],
      ['sidebar position', 'data-sidebar-position', () => create().patch({ sidebar: { position: 'end' } }), 'end'],
      ['sidebar style', 'data-sidebar-style', () => create().patch({ sidebar: { style: 'solid' } }), 'solid'],
    ] as const)('puts the %s on the document as %s and saves it', (_name, attribute, change, value) => {
      change();

      expect(root.getAttribute(attribute)).toBe(value);
      expect(storage.value).toContain(`"${value}"`);
    });

    it('lets the shell read the navbar, the sidebar and the layout as signals, of what is on the page', () => {
      const service = create();

      service.patch({ navbar: { height: 'tall' }, sidebar: { state: 'collapsed', position: 'end' }, layout: { contentWidth: 'full' } });

      expect(service.navbar()).toEqual({ style: 'glass', height: 'tall', position: 'fixed' });
      expect(service.sidebar()).toEqual({ state: 'collapsed', position: 'end', style: 'glass' });
      expect(service.layout().contentWidth).toBe('full');
    });

    it('keeps the other settings of a group when one is changed', () => {
      const service = create();
      service.patch({ navbar: { height: 'tall' } });

      service.patch({ navbar: { position: 'scrolling' } });

      expect(service.navbar()).toEqual({ style: 'glass', height: 'tall', position: 'scrolling' });
    });
  });

  describe('fonts', () => {
    it('loads nothing for the system font, and a family\'s stylesheet only when it is chosen', () => {
      const service = create();
      expect(fontLinks()).toEqual([]);

      service.setFontFamily('inter');

      expect(root.getAttribute('data-font')).toBe('inter');
      expect(fontLinks()).toEqual(['inter']);
      expect(document.head.querySelector('link[data-erp-font="inter"]')?.getAttribute('href')).toBe(FONT_FACES.inter.stylesheet);
      expect(document.head.querySelector('link[data-erp-font="inter"]')?.getAttribute('rel')).toBe('stylesheet');
    });

    it('loads a family once, however often it is chosen, and each family it is asked for', () => {
      const service = create();

      service.setFontFamily('inter');
      service.setFontFamily('open-sans');
      service.setFontFamily('inter');
      service.setFontFamily('system');

      expect(fontLinks()).toEqual(['inter', 'open-sans']);
    });

    it('loads what was saved, at start', () => {
      storage.value = serializeAppearance({ ...DEFAULT_APPEARANCE, fontFamily: 'nunito-sans' });

      create();

      expect(fontLinks()).toEqual(['nunito-sans']);
    });

    it('lets a screen load a family only to show its name in its own face', () => {
      const service = create();

      service.loadFont('noto-sans');

      expect(fontLinks()).toEqual(['noto-sans']);
      expect(root.getAttribute('data-font')).toBe('system');
    });

    it('tries again later for a family whose files could not be fetched', () => {
      const service = create();
      service.setFontFamily('inter');

      document.head.querySelector('link[data-erp-font="inter"]')?.dispatchEvent(new Event('error'));
      expect(fontLinks()).toEqual([]);

      service.setFontFamily('system');
      service.setFontFamily('inter');
      expect(fontLinks()).toEqual(['inter']);
    });
  });

  describe('colours', () => {
    it('writes the tones of a brand colour for both themes and caches them for the boot script', () => {
      const service = create();

      service.setPrimarySeed('#7c3aed');

      for (const name of PRIMARY_VARIABLES) {
        expect(root.style.getPropertyValue(name), name).toMatch(/^#[0-9a-f]{6}$/);
      }
      expect(service.primarySeed()).toBe('#7c3aed');
      expect(Object.keys(stored()['cache'] as object)).toHaveLength(10);
    });

    it('writes the tones of the secondary and the accent colour the same way, and their glow on the canvas', () => {
      const service = create();

      service.setSeed('secondary', '#7c3aed');
      service.setSeed('accent', '#facc15');

      expect(root.style.getPropertyValue('--erp-seed-secondary-dark-text')).toMatch(/^#[0-9a-f]{6}$/);
      expect(root.style.getPropertyValue('--erp-seed-accent-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
      expect(root.style.getPropertyValue('--erp-seed-glow-secondary-light')).toMatch(/^#[0-9a-f]{6}$/);
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
    });

    it('removes the tones again when the colour is cleared', () => {
      const service = create();
      service.setPrimarySeed('#7c3aed');

      service.setPrimarySeed(null);

      for (const name of SEED_VARIABLE_NAMES) {
        expect(root.style.getPropertyValue(name), name).toBe('');
      }
      expect(service.primarySeed()).toBeNull();
    });

    it.each(['red', '#12', 'url(x)', '#2563eb; --erp-color-bg: red'])('ignores %j', (value) => {
      const service = create();

      service.setPrimarySeed(value);
      service.patch({ seeds: { accent: value } });

      expect(service.primarySeed()).toBeNull();
      expect(service.seeds().accent).toBeNull();
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
      expect(storage.value).toBeNull();
    });

    it('makes the page light or dark by the background the person chose, whatever the mode says', () => {
      fakeSystemTheme(true);
      const service = create();
      service.setMode('system');
      expect(theme()).toBe('dark');
      expect(service.followsBackground()).toBe(false);

      service.setSeed('background', '#fffbe6');

      expect(theme()).toBe('light');
      expect(service.resolvedTheme()).toBe('light');
      expect(service.followsBackground()).toBe(true);
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('#fffbe6');
      expect(stored()['family']).toBe('light');

      service.setSeed('background', null);
      expect(theme()).toBe('dark');
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('');
    });

    it('writes the text colours of a text colour the person chose, for each theme', () => {
      const service = create();
      service.setMode('light');

      service.setSeed('text', '#3a2a10');

      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('#3a2a10');
      expect(root.style.getPropertyValue('--erp-seed-text-light-muted')).toMatch(/^#[0-9a-f]{6}$/);
    });
  });

  describe('the contrast guard', () => {
    it('never puts a combination that cannot be read on the page: it keeps the colours that last could be, and says why', () => {
      const service = create();
      service.setMode('light');
      service.setSeed('background', '#ffffff');
      const safe = root.style.cssText;
      expect(service.issues()).toEqual([]);

      service.setSeed('text', '#fafafa');

      expect(service.canSave()).toBe(false);
      expect(service.issues().map((issue) => issue.id)).toContain('text');
      expect(service.issues()[0]).toMatchObject({ theme: 'light', required: 4.5, advice: 'Make the text darker', roles: ['text', 'background'] });
      // What was asked for is kept for the screen to show; what is on the page is what last read.
      expect(service.seeds().text).toBe('#fafafa');
      expect(service.applied().seeds.text).toBeNull();
      expect(root.style.cssText).toBe(safe);
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).not.toBe('#fafafa');
      expect(storage.value).not.toContain('#fafafa');
    });

    it('applies the other settings of the same change: only the colours are held back', () => {
      const service = create();
      service.setSeed('background', '#ffffff');

      service.patch({ seeds: { text: '#fafafa' }, layout: { radius: 'round' }, density: 'compact' });

      expect(service.canSave()).toBe(false);
      expect(root.getAttribute('data-radius')).toBe('round');
      expect(root.getAttribute('data-density')).toBe('compact');
    });

    it('puts the colours on the page as soon as they read, and the issues go', () => {
      const service = create();
      service.setSeed('background', '#ffffff');
      service.setSeed('text', '#fafafa');

      service.setSeed('text', '#222222');

      expect(service.issues()).toEqual([]);
      expect(service.canSave()).toBe(true);
      expect(service.applied().seeds.text).toBe('#222222');
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('#222222');
    });

    it('checks match my device in both themes, and so refuses one text colour for the two built-in pages', () => {
      const service = create();
      service.setMode('system');

      service.setSeed('text', '#3a2a10');

      expect(service.issues().map((issue) => `${issue.id} in ${issue.theme}`)).toEqual(['text in dark']);
      expect(service.issues()[0].advice).toBe('Make the text lighter');
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('');

      service.setMode('light');
      expect(service.issues()).toEqual([]);
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('#3a2a10');
    });

    it('does not let a mode make the colours that are chosen unreadable', () => {
      const service = create();
      service.setMode('light');
      service.setSeed('text', '#3a2a10');
      expect(service.issues()).toEqual([]);

      service.setMode('dark');

      expect(service.issues().length).toBeGreaterThan(0);
      expect(service.applied().mode).toBe('light');
      expect(theme()).toBe('light');
      expect(service.mode()).toBe('dark');
    });

    it('puts the built-in colours in place of ones that cannot be read when a person\'s saved settings arrive, so a page never opens unreadable', () => {
      const service = create();
      service.setPrimarySeed('#7c3aed');

      service.replace(patchAppearance(DEFAULT_APPEARANCE, { mode: 'light', density: 'compact', seeds: { background: '#ffffff', text: '#fafafa', primary: '#0d9488' } }));

      expect(service.issues().length).toBeGreaterThan(0);
      expect(service.applied().seeds).toEqual({ ...NO_SEEDS, primary: '#0d9488' });
      expect(service.applied().density).toBe('compact');
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
    });

    it('never applies what the browser remembered if it cannot be read, whatever was stored (a theme that is unreadable at start)', () => {
      storage.value = JSON.stringify({
        ...patchAppearance(DEFAULT_APPEARANCE, { mode: 'light', seeds: { background: '#ffffff', text: '#fafafa' } }),
        family: 'light',
        cache: { '--erp-seed-bg': '#ffffff', '--erp-seed-text-light-base': '#fafafa' },
      });

      const service = create();

      expect(service.seeds()).toEqual(NO_SEEDS);
      expect(service.issues()).toEqual([]);
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('');
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('');
    });
  });

  describe('reset', () => {
    it('returns to the defaults and forgets what was saved', () => {
      fakeSystemTheme(false);
      const service = create();
      service.setMode('dark');
      service.setDensity('compact');
      service.setEffects('off');
      service.setTextScale('larger');
      service.setPrimarySeed('#7c3aed');
      service.patch({ layout: { radius: 'round' }, sidebar: { state: 'collapsed' } });
      service.setDefaults(patchAppearance(DEFAULT_APPEARANCE, { density: 'compact' }));

      service.reset();

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(theme()).toBe('light');
      expect(root.getAttribute('data-density')).toBe('comfortable');
      expect(root.getAttribute('data-effects')).toBe('full');
      expect(root.getAttribute('data-radius')).toBe('default');
      expect(root.style.getPropertyValue('--erp-text-scale')).toBe('');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
      expect(service.defaults()).toBeNull();
      expect(storage.value).toBeNull();
    });
  });

  describe('resetAll', () => {
    it('returns every setting to the built-in one when the organization has set none, and says what is on the page', () => {
      fakeSystemTheme(false);
      const service = create();
      service.setMode('dark');
      service.setSeed('primary', '#7c3aed');
      service.patch({ navbar: { height: 'tall' }, layout: { cardStyle: 'flat' }, sidebar: { position: 'end' } });
      service.setFontFamily('inter');

      service.resetAll();

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(theme()).toBe('light');
      expect(root.getAttribute('data-navbar-height')).toBe('default');
      expect(root.getAttribute('data-card-style')).toBe('raised');
      expect(root.getAttribute('data-font')).toBe('system');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
      expect(stored()).toMatchObject({ mode: 'light' });
    });

    it('returns every setting to the organization\'s default where it has one', () => {
      const service = create();
      service.setDefaults(patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', density: 'compact', seeds: { primary: '#0d9488' }, navbar: { style: 'solid' } }));
      service.setMode('light');
      service.patch({ layout: { radius: 'sharp' } });

      service.resetAll();

      expect(service.settings()).toMatchObject({ mode: 'dark', density: 'compact', navbar: { style: 'solid' }, layout: { radius: 'default' } });
      expect(service.primarySeed()).toBe('#0d9488');
      expect(theme()).toBe('dark');
      expect(root.getAttribute('data-navbar-style')).toBe('solid');
    });

    it('always works: with colours that cannot be read stored, in the settings, and in the organization\'s own defaults', () => {
      storage.value = JSON.stringify({ version: 1, mode: 'light', seeds: { background: '#ffffff', text: '#ffffff' }, cache: { '--erp-seed-bg': '#ffffff' } });
      const service = create();
      service.patch({ seeds: { background: '#ffffff', text: '#fefefe' }, density: 'compact' });
      expect(service.canSave()).toBe(false);

      service.resetAll();

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(service.issues()).toEqual([]);
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('');
      expect(root.getAttribute('data-density')).toBe('comfortable');

      // An organization that has itself chosen colours that cannot be read gets the built-in colours on the page, and the screens are told why.
      service.setDefaults(patchAppearance(DEFAULT_APPEARANCE, { mode: 'light', seeds: { background: '#ffffff', text: '#ffffff' } }));
      service.resetAll();
      expect(service.issues().length).toBeGreaterThan(0);
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('');
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).toBe('');
    });
  });

  describe('other tabs', () => {
    it('follows a change made in another tab, without writing it back', () => {
      const service = create();
      const write = vi.spyOn(storage, 'write');

      storage.value = serializeAppearance({ ...DEFAULT_APPEARANCE, mode: 'dark' });
      window.dispatchEvent(new StorageEvent('storage', { key: APPEARANCE_STORAGE_KEY }));

      expect(service.mode()).toBe('dark');
      expect(theme()).toBe('dark');
      expect(write).not.toHaveBeenCalled();
    });

    it('goes back to the defaults when another tab clears the storage', () => {
      const service = create();
      service.setMode('dark');

      storage.value = null;
      window.dispatchEvent(new StorageEvent('storage', { key: null }));

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
    });

    it('ignores changes to other keys', () => {
      const service = create();
      service.setMode('dark');

      storage.value = serializeAppearance({ ...DEFAULT_APPEARANCE, mode: 'light' });
      window.dispatchEvent(new StorageEvent('storage', { key: 'something.else' }));

      expect(service.mode()).toBe('dark');
    });
  });
});
