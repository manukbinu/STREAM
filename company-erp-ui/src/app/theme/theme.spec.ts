import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { APPEARANCE_STORAGE_KEY, DEFAULT_APPEARANCE, SEED_VARIABLE_NAMES, serializeAppearance } from './appearance';
import { SURFACE, TEXT_SURFACE, deriveBrandTones, parseHex, type Rgb } from './color';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from './theme';

/** What the engine writes for a brand colour's fill on the light surface: the seed, moved only as far as needed to stand out from it. */
const lightFill = (seed: string) => deriveBrandTones(parseHex(seed) as Rgb, SURFACE.light, TEXT_SURFACE.light).fill;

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

  beforeEach(() => {
    storage = new MemoryStorage();
    TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: storage }] });
  });

  afterEach(() => {
    root.removeAttribute('data-theme');
    root.removeAttribute('data-density');
    root.removeAttribute('data-effects');
    SEED_VARIABLE_NAMES.forEach((name) => root.style.removeProperty(name));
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

    it('follows the operating system when nothing is saved: dark', () => {
      fakeSystemTheme(true);
      create();

      expect(theme()).toBe('dark');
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
        seeds: { primary: '#0d9488' },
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
  });

  describe('mode', () => {
    it('applies and saves an explicit choice, whatever the system prefers', () => {
      fakeSystemTheme(false);
      const service = create();

      service.setMode('dark');

      expect(service.resolvedTheme()).toBe('dark');
      expect(theme()).toBe('dark');
      expect(JSON.parse(storage.value as string)).toMatchObject({ version: 1, mode: 'dark' });

      service.setMode('light');
      expect(theme()).toBe('light');
    });

    it('keeps following the system while in system mode, live', () => {
      const system = fakeSystemTheme(false);
      create();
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
      expect(JSON.parse(storage.value as string)).toMatchObject({ density: 'compact' });
    });
  });

  describe('effects', () => {
    it('is applied and saved, for each level', () => {
      const service = create();

      for (const level of ['reduced', 'off', 'full'] as const) {
        service.setEffects(level);

        expect(service.effects()).toBe(level);
        expect(root.getAttribute('data-effects')).toBe(level);
        expect(JSON.parse(storage.value as string)).toMatchObject({ effects: level });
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
        expect(JSON.parse(storage.value as string)).toMatchObject({ textScale: scale });
      }
    });

    it('adds nothing to the document at the default size, so the stylesheet default applies', () => {
      const service = create();
      service.setTextScale('large');

      service.setTextScale('default');

      expect(root.style.getPropertyValue('--erp-text-scale')).toBe('');
    });
  });

  describe('brand colour', () => {
    it('writes the tones for both themes and caches them for the boot script', () => {
      const service = create();

      service.setPrimarySeed('#7c3aed');

      for (const name of SEED_VARIABLE_NAMES) {
        expect(root.style.getPropertyValue(name), name).toMatch(/^#[0-9a-f]{6}$/);
      }
      expect(service.primarySeed()).toBe('#7c3aed');
      expect(Object.keys(JSON.parse(storage.value as string).cache)).toHaveLength(10);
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

      expect(service.primarySeed()).toBeNull();
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
      expect(storage.value).toBeNull();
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

      service.reset();

      expect(service.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(theme()).toBe('light');
      expect(root.getAttribute('data-density')).toBe('comfortable');
      expect(root.getAttribute('data-effects')).toBe('full');
      expect(root.style.getPropertyValue('--erp-text-scale')).toBe('');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
      expect(storage.value).toBeNull();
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
