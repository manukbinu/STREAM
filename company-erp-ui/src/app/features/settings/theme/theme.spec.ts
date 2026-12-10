import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { BRAND_PRESETS, ThemeService } from '@erp/theme';
import { ConfirmService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { ThemePage } from './theme';

describe('ThemePage', () => {
  const ask = vi.fn();
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({ providers: [...harness.providers, { provide: ConfirmService, useValue: { ask } }, { provide: PERMISSION_CHECKER, useValue: { can: () => false } }] });
  });

  afterEach(() => {
    harness.ready.set(false);
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  const http = () => TestBed.inject(HttpTestingController);

  async function render(said: Parameters<typeof harness.signIn>[0] = {}) {
    const sync = await harness.signIn(said);
    const fixture = TestBed.createComponent(ThemePage);
    fixture.detectChanges();
    // The themes of the person are asked for when the page opens.
    http().expectOne('/api/v1/settings/themes').flush([]);
    await settle();
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    /** The option called `name` of the control called `control`: "Default" is a choice of more than one. */
    const choose = async (control: string, name: string) => {
      const field = [...element.querySelectorAll('erp-appearance-field')].find((candidate) => candidate.querySelector('label')?.textContent?.trim() === control);
      [...(field?.querySelectorAll<HTMLButtonElement>('[role="radio"]') ?? [])].find((option) => option.textContent?.trim() === name)?.click();
      await refresh();
    };
    const type = async (label: string, value: string) => {
      typeInto(fieldByLabel(element, label), value);
      await refresh();
    };
    return { sync, element, refresh, choose, type, theme: TestBed.inject(ThemeService) };
  }

  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  it('shows what is in force now', async () => {
    const { element, theme } = await render({ own: { 'appearance.mode': 'dark', 'appearance.depth': 'strong' } });

    expect(headingText(element)).toBe('Theme');
    expect([...element.querySelectorAll('[role="radio"][aria-checked="true"]')].map((option) => option.textContent?.trim())).toEqual(expect.arrayContaining(['Dark', 'Comfortable', 'Full', 'Strong']));
    expect(theme.mode()).toBe('dark');
  });

  it('changes the theme, live, for the whole application', async () => {
    const { choose, theme } = await render();

    await choose('Colour theme', 'Dark');
    expect(theme.mode()).toBe('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');

    await choose('Colour theme', 'Light');
    expect(theme.mode()).toBe('light');
    expect(document.documentElement.getAttribute('data-theme')).toBe('light');
  });

  it('changes the spacing, the effects and the depth, live', async () => {
    const { choose, theme } = await render();

    await choose('Spacing', 'Compact');
    await choose('Visual effects', 'Reduced');
    await choose('Depth', 'Strong');

    expect([theme.density(), theme.effects(), theme.depth()]).toEqual(['compact', 'reduced', 'strong']);
    expect(['data-density', 'data-effects', 'data-depth'].map((name) => document.documentElement.getAttribute(name))).toEqual(['compact', 'reduced', 'strong']);
  });

  describe('the colours', () => {
    it('are five, each with the colour it has now and presets to choose from', async () => {
      const { element } = await render({ own: { 'appearance.primary': '#7c3aed' } });

      expect(fieldByLabel(element, 'Brand colour').value).toBe('#7c3aed');
      for (const label of ['Secondary colour', 'Accent colour', 'Page background', 'Text colour']) {
        expect(fieldByLabel(element, label).value).toBe('');
      }
    });

    it('can be typed, and a colour that is not whole is not taken', async () => {
      const { theme, type } = await render();

      await type('Accent colour', '#facc');
      expect(theme.seeds().accent).toBeNull();

      await type('Accent colour', '#facc15');
      expect(theme.seeds().accent).toBe('#facc15');
    });

    it('can be a preset, and the brand colour can be any of the six', async () => {
      const { element, refresh, theme } = await render();
      const [builtIn, second] = BRAND_PRESETS;
      const brand = [...element.querySelectorAll('erp-appearance-field')].find((field) => field.querySelector('label')?.textContent?.trim() === 'Brand colour') as HTMLElement;

      (brand.querySelector(`[role="radio"][aria-label="${second.name}"]`) as HTMLElement).click();
      await refresh();
      expect(theme.primarySeed()).toBe(second.seed);

      (brand.querySelector(`[role="radio"][aria-label="${builtIn.name}"]`) as HTMLElement).click();
      await refresh();
      expect(theme.primarySeed()).toBe(builtIn.seed);
    });

    it('can be put back to the built-in colour', async () => {
      const { element, refresh, theme } = await render({ own: { 'appearance.secondary': '#0d9488' } });

      element.querySelector<HTMLButtonElement>('button[aria-label="Use the built-in colour"]')?.click();
      await refresh();

      expect(theme.seeds().secondary).toBeNull();
    });

    it('go back to the organization\'s colour, which is what they are until the person chooses their own', async () => {
      const { element, refresh, theme } = await render({ values: { 'appearance.primary': '#0d9488' }, defaults: { 'appearance.primary': '#0d9488' } });
      expect(fieldByLabel(element, 'Brand colour').value).toBe('#0d9488');
      expect(element.querySelector('button[aria-label="Use the built-in colour"]')).toBeNull();

      typeInto(fieldByLabel(element, 'Brand colour'), '#7c3aed');
      await refresh();
      expect(theme.primarySeed()).toBe('#7c3aed');

      [...element.querySelectorAll('button')].find((button) => button.textContent?.trim() === "Use your organization's colour")?.click();
      await refresh();
      expect(theme.primarySeed()).toBe('#0d9488');
    });

    it('say how the text reads on the page that was chosen, in words', async () => {
      const { element, type } = await render();

      await type('Page background', '#ffffff');
      await type('Text colour', '#111827');

      expect(textOf(element)).toContain('against the page passes AA');
    });

    it('are not put on the page, and cannot be saved, when they cannot be read: the person is told which, how much, and what to do', async () => {
      const { element, type, theme } = await render();

      await type('Page background', '#ffffff');
      await type('Text colour', '#fafafa');

      const alert = element.querySelector('erp-alert[heading], erp-alert') as HTMLElement;
      expect(textOf(element)).toContain('These colours cannot be read, so they are not on the page');
      expect(textOf(element)).toMatch(/Text on the background is \d+\.\d+:1; 4\.5:1 is needed\. Make the text darker\./);
      expect(alert).not.toBeNull();
      expect(theme.canSave()).toBe(false);
      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(textOf(element)).toContain('these changes cannot be saved yet');
      // Never applied: the page still has the colours that last could be read (the white page, with its own ink), not the pale text that was asked for.
      expect(theme.settings().seeds.text).toBe('#fafafa');
      expect(theme.applied().seeds.text).toBeNull();
      expect(document.documentElement.style.getPropertyValue('--erp-seed-text-light-base')).not.toBe('#fafafa');
    });

    it('name the colour that has to change, beside it', async () => {
      const { element, type } = await render();

      await type('Page background', '#ffffff');
      await type('Text colour', '#fafafa');

      const field = [...element.querySelectorAll('erp-appearance-field')].find((candidate) => candidate.querySelector('label')?.textContent?.trim() === 'Text colour') as HTMLElement;
      expect(field.querySelector('.hint')?.textContent).toContain('Make the text darker.');
    });

    it('can be put right, and then the page is as it was chosen, and can be saved', async () => {
      const { element, type, theme } = await render();
      await type('Page background', '#ffffff');
      await type('Text colour', '#fafafa');
      expect(theme.canSave()).toBe(false);

      await type('Text colour', '#111827');

      expect(theme.canSave()).toBe(true);
      expect(textOf(element)).not.toContain('cannot be read');
      expect(theme.applied().seeds.text).toBe('#111827');
      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('can be thrown away, whatever state they are in', async () => {
      const { element, type, refresh, theme } = await render();
      await type('Page background', '#ffffff');
      await type('Text colour', '#fafafa');

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(theme.canSave()).toBe(true);
      expect(theme.seeds().background).toBeNull();
    });

    it('say that the background decides, and not the colour theme, while one is chosen', async () => {
      const { element, type } = await render();
      expect(textOf(element)).not.toContain('page background colour decides');

      await type('Page background', '#0f1626');

      expect(textOf(element)).toContain('Your page background colour decides whether the application is light or dark');
    });
  });

  describe('what the organization has set', () => {
    it('is shown switched off, with its value, in words, and the rest is free', async () => {
      const { element, choose, theme } = await render({ values: { 'appearance.mode': 'dark', 'appearance.primary': '#0d9488' }, defaults: { 'appearance.mode': 'dark', 'appearance.primary': '#0d9488' }, locked: ['appearance.mode', 'appearance.primary'] });

      expect(textOf(element)).toContain('Set by your organization');
      const mode = [...element.querySelectorAll('erp-appearance-field')].find((field) => field.querySelector('label')?.textContent?.trim() === 'Colour theme') as HTMLElement;
      expect([...mode.querySelectorAll<HTMLButtonElement>('[role="radio"]')].map((option) => [option.textContent?.trim(), option.disabled])).toEqual([
        ['Light', true],
        ['Dark', true],
        ['Match my device', true],
      ]);
      expect(fieldByLabel(element, 'Brand colour').disabled).toBe(true);
      expect(fieldByLabel(element, 'Brand colour').value).toBe('#0d9488');

      await choose('Colour theme', 'Light');
      expect(theme.mode()).toBe('dark');
      await choose('Spacing', 'Compact');
      expect(theme.density()).toBe('compact');
    });

    it('never makes the effects level the organization\'s: everybody keeps that choice', async () => {
      const { element, choose, theme } = await render({ values: { 'appearance.mode': 'dark' }, defaults: { 'appearance.mode': 'dark' }, locked: ['appearance.mode'] });

      await choose('Visual effects', 'Off');

      expect(theme.effects()).toBe('off');
      expect(textOf([...element.querySelectorAll('erp-appearance-field')].find((field) => field.textContent?.includes('Visual effects')) as Element)).not.toContain('Set by your organization');
    });
  });

  describe('keeping and forgetting', () => {
    it('keeps what was changed, says so, and sends only that', async () => {
      const { element, choose } = await render({ values: { 'appearance.primary': '#0d9488' }, defaults: { 'appearance.primary': '#0d9488' } });
      await choose('Colour theme', 'Dark');
      expect(textOf(element)).toContain('You have changes that are not saved yet.');

      buttonByName(element, 'Save').click();
      const request = await vi.waitFor(() => http().expectOne(PREFERENCES_URL));
      expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'dark' } });
      request.flush({ settings: request.request.body.settings });

      await vi.waitFor(() => expect(toasts()).toEqual(['Your appearance settings were saved.']));
    });

    it('throws a preview away when asked', async () => {
      const { element, choose, refresh, theme } = await render();
      await choose('Colour theme', 'Dark');

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(theme.mode()).toBe('system');
    });

    it('goes back to the defaults only after asking, and for the theme\'s own settings only', async () => {
      const { element } = await render({ own: { 'appearance.mode': 'dark', 'typography.scale': 'large' } });

      ask.mockResolvedValueOnce(false);
      buttonByName(element, 'Reset to defaults').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalledOnce());
      http().expectNone(PREFERENCES_URL);

      buttonByName(element, 'Reset to defaults').click();
      const request = await vi.waitFor(() => http().expectOne(PREFERENCES_URL));
      expect(request.request.body).toEqual({ settings: { 'typography.scale': 'large' } });
      request.flush({ settings: request.request.body.settings });
      await vi.waitFor(() => expect(toasts()).toEqual(['Your appearance settings were reset.']));
    });
  });

  it('has the person\'s themes, and a sample of what the choices look like', async () => {
    const { element } = await render();

    expect(element.querySelector('erp-custom-themes')).not.toBeNull();
    expect(element.querySelector('erp-appearance-sample')).not.toBeNull();
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, type } = await render();
    await expectNoAxeViolations(element);

    await type('Page background', '#ffffff');
    await type('Text colour', '#fafafa');
    await expectNoAxeViolations(element);
  });
});
