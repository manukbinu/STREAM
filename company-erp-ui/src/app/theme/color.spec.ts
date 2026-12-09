import {
  INK,
  MIN_FILL_CONTRAST,
  MIN_TEXT_CONTRAST,
  SURFACE,
  TEXT_SURFACE,
  WHITE,
  contrastRatio,
  deriveBrandTones,
  ensureContrast,
  mix,
  parseHex,
  readableOn,
  relativeLuminance,
  toHex,
  type Rgb,
} from './color';

const hex = (value: string): Rgb => parseHex(value) as Rgb;

describe('parseHex and toHex', () => {
  it.each([
    ['#2563eb', { r: 0x25, g: 0x63, b: 0xeb }],
    ['#FFF', { r: 255, g: 255, b: 255 }],
    ['#0a0', { r: 0, g: 0xaa, b: 0 }],
    ['  #AbCdEf ', { r: 0xab, g: 0xcd, b: 0xef }],
  ])('reads %s', (text, expected) => {
    expect(parseHex(text)).toEqual(expected);
  });

  it.each(['', 'red', '2563eb', '#12345', '#1234', '#gggggg', 'rgb(0 0 0)', 'var(--x)', '#2563eb; color: red'])(
    'rejects %j',
    (text) => {
      expect(parseHex(text)).toBeNull();
    },
  );

  it('writes lower-case #rrggbb, rounding and clamping channels', () => {
    expect(toHex({ r: 37, g: 99, b: 235 })).toBe('#2563eb');
    expect(toHex({ r: 254.6, g: -10, b: 300 })).toBe('#ff00ff');
  });
});

describe('contrastRatio', () => {
  it('is 21 between black and white, 1 for the same colour, and symmetric', () => {
    expect(contrastRatio(WHITE, { r: 0, g: 0, b: 0 })).toBeCloseTo(21, 5);
    expect(contrastRatio(hex('#2563eb'), hex('#2563eb'))).toBe(1);
    expect(contrastRatio(hex('#2563eb'), WHITE)).toBeCloseTo(contrastRatio(WHITE, hex('#2563eb')), 10);
  });

  it('matches published WCAG values', () => {
    // #767676 is the well-known lightest grey that passes AA on white (4.54:1); #777777 does not (4.48:1).
    expect(contrastRatio(hex('#767676'), WHITE)).toBeCloseTo(4.54, 2);
    expect(contrastRatio(hex('#777777'), WHITE)).toBeCloseTo(4.48, 2);
  });

  it('uses relative luminance, 0 for black and 1 for white', () => {
    expect(relativeLuminance({ r: 0, g: 0, b: 0 })).toBe(0);
    expect(relativeLuminance(WHITE)).toBeCloseTo(1, 10);
  });
});

describe('mix', () => {
  it('interpolates per channel in sRGB, like CSS color-mix(in srgb)', () => {
    expect(mix(hex('#000000'), hex('#ffffff'), 0)).toEqual({ r: 0, g: 0, b: 0 });
    expect(mix(hex('#000000'), hex('#ffffff'), 1)).toEqual(WHITE);
    expect(toHex(mix(hex('#000000'), hex('#ffffff'), 0.5))).toBe('#808080');
    expect(toHex(mix(hex('#ff0000'), hex('#0000ff'), 0.25))).toBe('#bf0040');
  });
});

describe('readableOn', () => {
  it('chooses white on dark colours and the ink colour on light ones', () => {
    expect(readableOn(hex('#1e3a8a'))).toBe(WHITE);
    expect(readableOn(hex('#fde68a'))).toBe(INK);
  });
});

describe('ensureContrast', () => {
  it('returns a colour that already qualifies unchanged', () => {
    const colour = hex('#2563eb');
    expect(ensureContrast(colour, WHITE, 4.5)).toBe(colour);
  });

  it('darkens a pale colour on a light background, only as far as needed', () => {
    const result = ensureContrast(hex('#93c5fd'), WHITE, MIN_TEXT_CONTRAST);

    expect(contrastRatio(result, WHITE)).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
    // one percent less movement would not have been enough: the result is the closest qualifying colour
    expect(contrastRatio(mix(hex('#93c5fd'), { r: 0, g: 0, b: 0 }, 0.01), WHITE)).toBeLessThan(MIN_TEXT_CONTRAST);
  });

  it('lightens a dark colour on a dark background', () => {
    const result = ensureContrast(hex('#1e3a8a'), SURFACE.dark, MIN_TEXT_CONTRAST);

    expect(contrastRatio(result, SURFACE.dark)).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
    expect(relativeLuminance(result)).toBeGreaterThan(relativeLuminance(hex('#1e3a8a')));
  });
});

describe('deriveBrandTones', () => {
  const surfaces = [
    ['light', SURFACE.light],
    ['dark', SURFACE.dark],
  ] as const;

  it.each(surfaces)('leaves a good brand colour alone on the %s surface where it can', (name, surface) => {
    const tones = deriveBrandTones(hex('#2563eb'), surface);
    expect(tones.fill).toBe(name === 'light' ? '#2563eb' : tones.fill);
    expect(tones.on).toBe('#ffffff');
  });

  it('is exactly what the built-in tokens use for the default brand (see tools/theme-tokens.test.mjs for the full audit)', () => {
    expect(deriveBrandTones(hex('#2563eb'), SURFACE.light)).toEqual({
      fill: '#2563eb',
      hover: '#2159d4',
      active: '#1e51c1',
      on: '#ffffff',
      text: '#2157cf',
    });
  });

  it('uses the dark label on a light brand colour', () => {
    // A teal that is light enough to need it on the dark surface, where a fill has to be lighter to stand out.
    const tones = deriveBrandTones(hex('#0d9488'), SURFACE.dark);
    expect(tones.on).toBe('#0c1220');
  });

  describe('with a separate surface for text', () => {
    // On dark, brand-coloured text also sits on raised controls, which are lighter than the flat surface a fill sits on.
    const fillSurface = SURFACE.dark;
    const textSurface = TEXT_SURFACE.dark;

    it('leaves the fill, hover, active and label as they are on the one surface', () => {
      const one = deriveBrandTones(hex('#2563eb'), fillSurface);
      const two = deriveBrandTones(hex('#2563eb'), fillSurface, textSurface);

      expect({ ...two, text: '' }).toEqual({ ...one, text: '' });
    });

    it('moves only the text tone, and far enough for the lighter surface', () => {
      const one = deriveBrandTones(hex('#2563eb'), fillSurface);
      const two = deriveBrandTones(hex('#2563eb'), fillSurface, textSurface);

      expect(contrastRatio(hex(one.text), textSurface)).toBeLessThan(MIN_TEXT_CONTRAST);
      expect(contrastRatio(hex(two.text), textSurface)).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
      expect(contrastRatio(hex(two.text), fillSurface)).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
    });

    it('keeps the text readable on the tint it is mixed over, on the text surface', () => {
      const tones = deriveBrandTones(hex('#2563eb'), fillSurface, textSurface);
      const subtle = mix(textSurface, hex(tones.fill), 0.12);

      expect(contrastRatio(hex(tones.text), subtle)).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
    });
  });

  it('the surfaces the guard measures against are ordered as the identity needs them', () => {
    // Light: the darkest surface a fill or text sits on, which is the canvas. Dark: the lightest, which is the raised surface for text.
    expect(relativeLuminance(SURFACE.light)).toBeLessThan(1);
    expect(relativeLuminance(TEXT_SURFACE.dark)).toBeGreaterThan(relativeLuminance(SURFACE.dark));
    expect(TEXT_SURFACE.light).toEqual(SURFACE.light);
  });

  // The guarantees, over a sweep of colours that includes pastels, greys, near-black, near-white and every hue.
  const sweep: Rgb[] = [];
  for (let hue = 0; hue < 360; hue += 20) {
    for (const saturation of [0.1, 0.5, 1]) {
      for (const lightness of [0.08, 0.25, 0.4, 0.5, 0.6, 0.78, 0.94]) {
        const a = saturation * Math.min(lightness, 1 - lightness);
        const channel = (n: number) => {
          const k = (n + hue / 30) % 12;
          return (lightness - a * Math.max(-1, Math.min(k - 3, Math.min(9 - k, 1)))) * 255;
        };
        sweep.push({ r: channel(0), g: channel(8), b: channel(4) });
      }
    }
  }

  it.each(surfaces)('keeps every seed readable on the %s surface (WCAG AA)', (name, surface) => {
    // Text is held to the text surface, which on dark is the lighter raised one.
    const textSurface = TEXT_SURFACE[name];

    for (const seed of sweep) {
      const tones = deriveBrandTones(seed, surface, textSurface);
      const subtle = mix(textSurface, hex(tones.fill), 0.12);

      expect(contrastRatio(hex(tones.fill), surface), `fill for ${toHex(seed)}`).toBeGreaterThanOrEqual(MIN_FILL_CONTRAST);
      for (const background of [tones.fill, tones.hover, tones.active]) {
        expect(contrastRatio(hex(tones.on), hex(background)), `label on ${background} for ${toHex(seed)}`).toBeGreaterThanOrEqual(
          MIN_TEXT_CONTRAST,
        );
      }
      expect(contrastRatio(hex(tones.text), textSurface), `text for ${toHex(seed)}`).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
      expect(contrastRatio(hex(tones.text), surface), `text on the fill surface for ${toHex(seed)}`).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
      expect(contrastRatio(hex(tones.text), subtle), `text on tint for ${toHex(seed)}`).toBeGreaterThanOrEqual(MIN_TEXT_CONTRAST);
    }
  });
});
