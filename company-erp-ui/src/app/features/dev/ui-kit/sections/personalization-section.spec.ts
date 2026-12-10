import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, DEFAULT_APPEARANCE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { fieldByLabel, typeInto } from '../../../../../testing/dom';
import { chooseOption } from '../../../../../testing/financial';
import { KitPersonalizationSection } from './personalization-section';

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

describe('KitPersonalizationSection', () => {
  const root = document.documentElement;

  function render() {
    const fixture = TestBed.createComponent(KitPersonalizationSection);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const card = (heading: string) => element.querySelector(`erp-card[heading="${heading}"]`) as HTMLElement;
    const options = () => card('Personalization options');
    /** The option of a row of choices (the row is the segmented control that has the name). */
    const choose = (row: string, option: string) => {
      const control = [...options().querySelectorAll('erp-segmented-control')].find((candidate) => candidate.querySelector('label, .label')?.textContent?.trim() === row) as HTMLElement;
      const radio = [...control.querySelectorAll<HTMLElement>('[role="radio"]')].find((candidate) => candidate.textContent?.trim() === option) as HTMLElement;
      radio.click();
      fixture.detectChanges();
    };
    const press = (scope: ParentNode, name: string) => {
      ([...scope.querySelectorAll('button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement).click();
      fixture.detectChanges();
    };
    return { fixture, element, card, options, choose, press, theme: TestBed.inject(ThemeService) };
  }

  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));

  afterEach(() => {
    [...root.getAttributeNames()].forEach((name) => root.removeAttribute(name));
    root.removeAttribute('style');
    document.head.querySelectorAll('link[data-erp-font]').forEach((link) => link.remove());
  });

  it('has a card for each component and one for the options', () => {
    const { element } = render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual([
      'Colour picker',
      'Slider',
      'Image upload',
      'Personalization options',
    ]);
  });

  describe('the colour picker', () => {
    it('says in words whether a colour reads, with a drawing, for one that does and one that does not', () => {
      const { card } = render();
      const verdicts = [...card('Colour picker').querySelectorAll('.contrast')].map((verdict) => verdict.textContent?.trim()).filter(Boolean);

      expect(verdicts.some((verdict) => /^\d+\.\d:1 against the page passes AA$/.test(verdict as string))).toBe(true);
      expect(verdicts.some((verdict) => /^\d+\.\d:1 against the page fails AA$/.test(verdict as string))).toBe(true);
      expect(card('Colour picker').querySelectorAll('.contrast erp-icon').length).toBeGreaterThanOrEqual(2);
    });

    it('never lets half a code leave a picker: typing the beginning of one leaves what was there', () => {
      const { card, fixture } = render();
      const note = () => card('Colour picker').querySelector('.note')?.textContent?.trim();
      const field = card('Colour picker').querySelector('erp-color-picker[ariaLabel="Brand colour"] input[type="text"]') as HTMLInputElement;
      expect(note()).toBe('The colour is #7c3aed.');

      typeInto(field, '#0d94');
      fixture.detectChanges();
      expect(note()).toBe('The colour is #7c3aed.');

      typeInto(field, '#0d9488');
      fixture.detectChanges();
      expect(note()).toBe('The colour is #0d9488.');
    });

    it('says a colour is required, once it has been left', () => {
      const { card, fixture } = render();
      const required = card('Colour picker').querySelector('erp-color-picker[label="Brand colour"] input[type="text"]') as HTMLInputElement;
      expect(card('Colour picker').querySelector('.error')).toBeNull();

      required.dispatchEvent(new Event('blur'));
      fixture.detectChanges();

      expect(card('Colour picker').querySelector('.error')?.textContent?.trim()).toBe('Brand colour is required.');
    });
  });

  describe('the slider', () => {
    it('reads out a number and, where each step has a word, the word', () => {
      const { card } = render();
      const readouts = [...card('Slider').querySelectorAll('.readout')].map((readout) => readout.textContent?.trim());

      expect(readouts).toContain('35%');
      expect(readouts).toContain('Default');
      expect(readouts).toContain('0.3');
    });

    it('is moved by the keyboard, and what it holds follows', () => {
      const { card, fixture } = render();
      const volume = card('Slider').querySelector('erp-slider[ariaLabel="Volume"] input') as HTMLInputElement;

      volume.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true, cancelable: true }));
      fixture.detectChanges();

      expect(card('Slider').textContent).toContain('The volume is 10.');
    });
  });

  describe('the image upload', () => {
    it('shows a picture that is in use, and goes when it is removed, to come back when it is asked for', () => {
      const { card, press, fixture } = render();
      expect(card('Image upload').querySelector('img[alt="The image in use"]')).not.toBeNull();
      const first = card('Image upload').querySelector('erp-image-upload[label="Current logo"]') as HTMLElement;

      press(first, 'Remove');
      expect(card('Image upload').querySelector('erp-image-upload[label="Current logo"]')).toBeNull();

      press(card('Image upload'), 'Bring the picture back');
      fixture.detectChanges();
      expect(card('Image upload').querySelector('erp-image-upload[label="Current logo"]')).not.toBeNull();
    });

    it('shows what the server said', () => {
      const { card } = render();

      expect(card('Image upload').textContent).toContain('The server did not accept that picture');
    });

    it('says it is busy while a picture is being sent, and is not afterwards', () => {
      vi.useFakeTimers();
      const { card, press, fixture } = render();
      const upload = () => card('Image upload').querySelector('erp-image-upload[ariaLabel="Background"][busy], erp-image-upload .zone[data-busy]');
      expect(upload()).toBeNull();

      press(card('Image upload'), 'Pretend to send');
      expect(card('Image upload').querySelector('.zone[data-busy]')).not.toBeNull();

      vi.advanceTimersByTime(2000);
      fixture.detectChanges();
      expect(card('Image upload').querySelector('.zone[data-busy]')).toBeNull();
      vi.useRealTimers();
    });
  });

  describe('the options', () => {
    it('start as the engine has them', async () => {
      const { options, theme, fixture } = render();
      // A model on a control is written to it in the next microtask.
      await fixture.whenStable();
      fixture.detectChanges();

      expect(theme.settings()).toEqual(DEFAULT_APPEARANCE);
      const checked = [...options().querySelectorAll('[role="radio"][aria-checked="true"]')].map((radio) => radio.textContent?.trim());
      expect(checked).toEqual(['Default', 'Default', 'Raised', 'Raised', 'Plain', 'Inset', 'Default', 'Regular']);
      expect(options().querySelector('erp-select button[role="combobox"]')?.textContent?.trim()).toContain('System font');
    });

    it.each([
      ['Depth', 'Strong', 'data-depth', 'strong'],
      ['Corners', 'Round', 'data-radius', 'round'],
      ['Cards', 'Flat', 'data-card-style', 'flat'],
      ['Buttons', 'Flat', 'data-button-style', 'flat'],
      ['Tables', 'Striped', 'data-table-style', 'striped'],
      ['Fields', 'Outlined', 'data-field-style', 'outlined'],
      ['Icons', 'Large', 'data-icon-size', 'large'],
      ['Text weight', 'Medium', 'data-weight', 'medium'],
    ])('puts %s: %s on the whole page, through the engine', (row, option, attribute, value) => {
      const { choose, options } = render();

      choose(row, option);

      expect(root.getAttribute(attribute)).toBe(value);
      expect([...options().querySelectorAll('[role="radio"][aria-checked="true"]')].map((radio) => radio.textContent?.trim())).toContain(option);
    });

    it('puts a font on the whole page, and brings in its files only when it is chosen', async () => {
      const { options, fixture } = render();
      expect(root.getAttribute('data-font')).toBe('system');
      expect(document.head.querySelector('link[data-erp-font]')).toBeNull();

      await chooseOption(options(), 'Font', 'Open Sans');
      fixture.detectChanges();

      expect(root.getAttribute('data-font')).toBe('open-sans');
      expect(document.head.querySelector('link[data-erp-font="open-sans"]')?.getAttribute('href')).toBe('font-open-sans.css');
    });

    it('applies a colour that is chosen, for every one of the five', () => {
      const { options, fixture, theme } = render();

      for (const [label, colour] of [['Primary colour', '#7c3aed'], ['Secondary colour', '#e11d48'], ['Accent colour', '#facc15'], ['Page background', '#fffbe6']] as const) {
        typeInto(fieldByLabel(options(), label), colour);
        fixture.detectChanges();
      }

      expect(theme.seeds()).toMatchObject({ primary: '#7c3aed', secondary: '#e11d48', accent: '#facc15', background: '#fffbe6' });
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('#fffbe6');
    });

    it('does not put colours that cannot be read on the page, and says why', () => {
      const { options, fixture, theme } = render();
      typeInto(fieldByLabel(options(), 'Page background'), '#ffffff');
      fixture.detectChanges();
      expect(options().querySelector('erp-alert')).toBeNull();

      typeInto(fieldByLabel(options(), 'Text colour'), '#fafafa');
      fixture.detectChanges();

      expect(theme.canSave()).toBe(false);
      expect(options().querySelector('erp-alert')?.textContent).toContain('Text on the background is');
      expect(options().querySelector('erp-alert')?.textContent).toContain('Make the text darker');
      // The page is the white the person chose, and the text on it is the built-in ink: never the pale colour that was asked for.
      expect(root.style.getPropertyValue('--erp-seed-bg')).toBe('#ffffff');
      expect(root.style.getPropertyValue('--erp-seed-text-light-base')).not.toBe('#fafafa');
    });

    it('says how the text colour reads on the page that was chosen', () => {
      const { options, fixture } = render();
      typeInto(fieldByLabel(options(), 'Page background'), '#ffffff');
      typeInto(fieldByLabel(options(), 'Text colour'), '#222222');
      fixture.detectChanges();

      expect(options().textContent).toMatch(/\d+\.\d:1 against the page passes AA/);
    });

    it('puts every setting back with "Reset every setting"', async () => {
      const { choose, options, press, fixture, theme } = render();
      choose('Corners', 'Round');
      await chooseOption(options(), 'Font', 'Inter');
      typeInto(fieldByLabel(options(), 'Primary colour'), '#7c3aed');
      fixture.detectChanges();

      press(options(), 'Reset every setting');

      expect(theme.settings()).toEqual(DEFAULT_APPEARANCE);
      expect(root.getAttribute('data-radius')).toBe('default');
      expect(root.getAttribute('data-font')).toBe('system');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
    });

    it('shows every tone of badge, the two chosen colours among them', () => {
      const { options } = render();

      expect([...options().querySelectorAll('erp-status-badge')].map((badge) => badge.getAttribute('data-tone'))).toEqual(['neutral', 'success', 'warning', 'danger', 'info', 'secondary', 'accent']);
    });
  });

  it('has no accessibility violations (colour contrast is audited on the tokens and in the browser)', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  }, 30_000);

  it('has none with colours chosen, a colour that is refused, and a flat, round, outlined page', async () => {
    const { element, choose, options, fixture } = render();
    choose('Corners', 'Sharp');
    choose('Cards', 'Flat');
    choose('Buttons', 'Flat');
    choose('Fields', 'Outlined');
    typeInto(fieldByLabel(options(), 'Page background'), '#ffffff');
    typeInto(fieldByLabel(options(), 'Text colour'), '#fafafa');
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  }, 30_000);
});
