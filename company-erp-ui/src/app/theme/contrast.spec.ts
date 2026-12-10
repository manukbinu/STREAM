import { DEFAULT_APPEARANCE, patchAppearance, type AppearanceSettings } from './appearance';
import { MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, checkAppearance, contrastOf, contrastRatio, floorRatio, safeFallback, themesToCheck } from './contrast';
import { NO_SEEDS, type Seeds } from './palette';

const settings = (seeds: Partial<Seeds>, mode: AppearanceSettings['mode'] = 'light'): AppearanceSettings =>
  patchAppearance(DEFAULT_APPEARANCE, { mode, seeds: { ...NO_SEEDS, ...seeds } });

describe('the contrast maths', () => {
  it.each([
    ['#000000', '#ffffff', 21],
    ['#ffffff', '#ffffff', 1],
    ['#767676', '#ffffff', 4.54],
    ['#777777', '#ffffff', 4.48],
    ['#0000ff', '#ffffff', 8.59],
    ['#ff0000', '#ffffff', 4],
  ])('%s on %s is %s:1, whichever way round', (a, b, expected) => {
    expect(contrastOf(a, b)).toBeCloseTo(expected, 1);
    expect(contrastOf(b, a)).toBe(contrastOf(a, b));
  });

  it('has the same ratio as the colour maths, and none for what is not a colour', () => {
    expect(contrastOf('#2563eb', '#e8edf5')).toBe(contrastRatio({ r: 0x25, g: 0x63, b: 0xeb }, { r: 0xe8, g: 0xed, b: 0xf5 }));
    expect(contrastOf('red', '#ffffff')).toBeNull();
    expect(contrastOf('#ffffff', 'url(x)')).toBeNull();
  });

  it('knows the two thresholds of WCAG 2.2 AA', () => {
    expect(MIN_TEXT_CONTRAST).toBe(4.5);
    expect(MIN_UI_CONTRAST).toBe(3);
  });

  it('cuts a ratio and never rounds it up, so that 4.496 does not read as the 4.5 that would pass', () => {
    expect(floorRatio(4.496)).toBe(4.49);
    expect(floorRatio(4.496, 1)).toBe(4.4);
    expect(floorRatio(4.5)).toBe(4.5);
    expect(floorRatio(4.86, 1)).toBe(4.8);
    expect(floorRatio(2.1)).toBe(2.1);
    expect(floorRatio(21)).toBe(21);
  });
});

describe('themesToCheck', () => {
  it('is the chosen mode, both themes for match my device, and the family of a page background of the person\'s own', () => {
    expect(themesToCheck(settings({}, 'light'))).toEqual(['light']);
    expect(themesToCheck(settings({}, 'dark'))).toEqual(['dark']);
    expect(themesToCheck(settings({}, 'system'))).toEqual(['light', 'dark']);
    expect(themesToCheck(settings({ background: '#0a1a2f' }, 'light'))).toEqual(['dark']);
    expect(themesToCheck(settings({ background: '#fffbe6' }, 'system'))).toEqual(['light']);
  });
});

describe('checkAppearance', () => {
  it('finds nothing wrong with the built-in colours, in any mode', () => {
    for (const mode of ['light', 'dark', 'system'] as const) {
      expect(checkAppearance(settings({}, mode))).toEqual([]);
    }
  });

  it('finds nothing wrong with colours that read', () => {
    expect(checkAppearance(settings({ background: '#fffbe6', text: '#3a2a10', primary: '#7c3aed', secondary: '#0d9488', accent: '#e11d48' }))).toEqual([]);
    expect(checkAppearance(settings({ background: '#0a1a2f', text: '#e8eef7', primary: '#facc15' }, 'dark'))).toEqual([]);
  });

  it('says text that is too pale on a light background is too pale, with the ratio it has and what to do', () => {
    const [issue] = checkAppearance(settings({ background: '#ffffff', text: '#cccccc' }));

    expect(issue).toMatchObject({
      id: 'text',
      label: 'Text on the background',
      theme: 'light',
      foreground: '#cccccc',
      required: 4.5,
      roles: ['text', 'background'],
      advice: 'Make the text darker',
    });
    // The worst of the surfaces it sits on is the glass of the sidebar, which is a little greyer than the page.
    expect(issue.background).toMatch(/^#[0-9a-f]{6}$/);
    expect(issue.ratio).toBeGreaterThan(1.1);
    expect(issue.ratio).toBeLessThan(1.7);
    expect(issue.summary).toBe(`Text on the background is ${issue.ratio}:1; 4.5:1 is needed. Make the text darker.`);
  });

  it('says text that is too dark on a dark background is too dark', () => {
    const [issue] = checkAppearance(settings({ background: '#0a1a2f', text: '#223344' }));

    expect(issue.advice).toBe('Make the text lighter');
    expect(issue.theme).toBe('dark');
  });

  it('names the worst surface, not only the page: text that reads on the page but not on a well is found', () => {
    // Just over 4.5:1 on white, and under it on the glass layer of the sidebar (which is a little darker than the page at its worst).
    const found = checkAppearance(settings({ background: '#ffffff', text: '#767676' }));

    expect(found.some((issue) => issue.id === 'text' && issue.ratio >= 3 && issue.ratio < 4.5)).toBe(true);
  });

  it('checks match my device in both themes and says which one fails', () => {
    const found = checkAppearance(settings({ text: '#222222' }, 'system'));

    expect(found.map((issue) => `${issue.id} ${issue.theme}`)).toEqual(['text dark']);
    expect(found[0].summary).toContain('in the dark theme');
    expect(checkAppearance(settings({ text: '#222222' }, 'light'))).toEqual([]);
  });

  it('holds the status colours to account only on a page of the person\'s own, and names the background as the cause', () => {
    // A grey that is neither light nor dark enough for any colour to read on it.
    const found = checkAppearance(settings({ background: '#6e6e6e' }));

    expect(found.length).toBeGreaterThan(0);
    for (const issue of found.filter((entry) => /^(success|warning|danger|info)-/.test(entry.id))) {
      expect(issue.roles).toEqual(['background']);
      expect(issue.advice).toBe('Choose a lighter or darker background colour');
    }
    expect(checkAppearance(settings({ primary: '#ffffff' }))).toEqual([]);
  });
});

describe('safeFallback', () => {
  it('is the same settings when they read', () => {
    const fine = settings({ background: '#fffbe6', text: '#3a2a10' });

    expect(safeFallback(fine)).toBe(fine);
  });

  it('puts back the colours behind each issue, and keeps everything else', () => {
    const wrong = patchAppearance(settings({ background: '#ffffff', text: '#fafafa', primary: '#7c3aed' }), { density: 'compact', layout: { radius: 'round' } });

    const repaired = safeFallback(wrong);

    expect(repaired.seeds).toEqual({ ...NO_SEEDS, primary: '#7c3aed' });
    expect(repaired.density).toBe('compact');
    expect(repaired.layout.radius).toBe('round');
    expect(checkAppearance(repaired)).toEqual([]);
  });

  it('always reads, whatever colours are asked for', () => {
    const colours = ['#000000', '#ffffff', '#808080', '#7a8794', '#fffbe6', '#0a1a2f', '#facc15'];
    for (const background of [null, ...colours]) {
      for (const text of [null, ...colours]) {
        for (const mode of ['light', 'dark', 'system'] as const) {
          expect(checkAppearance(safeFallback(settings({ background, text, primary: '#facc15', accent: '#ffffff' }, mode))), `${background} ${text} ${mode}`).toEqual([]);
        }
      }
    }
  });
});
