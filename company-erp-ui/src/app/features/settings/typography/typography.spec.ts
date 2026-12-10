import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { ConfirmService, NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { TypographyPage } from './typography';

describe('TypographyPage', () => {
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    TestBed.configureTestingModule({ providers: [...harness.providers, { provide: ConfirmService, useValue: { ask: vi.fn().mockResolvedValue(true) } }] });
  });

  afterEach(() => {
    harness.ready.set(false);
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  async function render(said: Parameters<typeof harness.signIn>[0] = {}) {
    const sync = await harness.signIn(said);
    const fixture = TestBed.createComponent(TypographyPage);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    const radios = () => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
    const choose = async (name: string) => {
      radios().find((option) => option.textContent?.trim() === name)?.click();
      await refresh();
    };
    return { sync, element, refresh, radios, choose, theme: TestBed.inject(ThemeService) };
  }

  it('is the typeface, the size and the weight, and shows what is in force now', async () => {
    const { element, radios } = await render({ own: { 'typography.scale': 'large' } });

    expect(headingText(element)).toBe('Typography');
    expect(radios().map((option) => option.textContent?.trim())).toEqual(['Small', 'Default', 'Large', 'Larger', 'Regular', 'Medium']);
    expect(radios().filter((option) => option.getAttribute('aria-checked') === 'true').map((option) => option.textContent?.trim())).toEqual(['Large', 'Regular']);
    expect(element.querySelector('erp-select .trigger')?.textContent).toContain('System font');
  });

  it('makes the text of the whole application larger or smaller, live', async () => {
    const { choose, theme } = await render();

    await choose('Large');
    expect(theme.textScale()).toBe('large');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('1.125');

    await choose('Small');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('0.875');

    await choose('Default');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('');
  });

  it('makes the text heavier, live', async () => {
    const { choose, theme } = await render();

    await choose('Medium');

    expect(theme.fontWeight()).toBe('medium');
    expect(document.documentElement.getAttribute('data-weight')).toBe('medium');
  });

  it('changes the typeface of the whole application, live, from a list that shows each in its own face', async () => {
    const { element, refresh, theme } = await render();

    (element.querySelector('erp-select .trigger') as HTMLButtonElement).click();
    await settle();
    const options = [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
    expect(options.map((option) => option.textContent?.trim())).toEqual(['System font', 'Inter', 'Source Sans 3', 'Noto Sans', 'Open Sans', 'Nunito Sans']);
    expect((options[2].querySelector('.option-label') as HTMLElement).style.fontFamily).toContain('Source Sans 3 Variable');
    options[2].click();
    await refresh();

    expect(theme.fontFamily()).toBe('source-sans-3');
    expect(document.documentElement.getAttribute('data-font')).toBe('source-sans-3');
    expect(element.querySelector('erp-select .trigger')?.textContent).toContain('Source Sans 3');
  });

  it('keeps only what the person changed, and says so', async () => {
    const { element, choose } = await render({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' } });
    await choose('Larger');
    expect(textOf(element)).toContain('You have changes that are not saved yet.');

    buttonByName(element, 'Save').click();
    const request = await vi.waitFor(() => TestBed.inject(HttpTestingController).expectOne(PREFERENCES_URL));
    expect(request.request.body).toEqual({ settings: { 'typography.scale': 'larger' } });
    request.flush({ settings: request.request.body.settings });

    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Your typography settings were saved.']));
  });

  it('shows what the organization has set for everybody switched off, with its value, and the rest as it was', async () => {
    const { element, radios, choose, theme } = await render({
      values: { 'typography.family': 'inter', 'typography.weight': 'medium' },
      defaults: { 'typography.family': 'inter', 'typography.weight': 'medium' },
      locked: ['typography.family', 'typography.weight'],
    });

    expect(textOf(element)).toContain('Set by your organization');
    expect((element.querySelector('erp-select .trigger') as HTMLButtonElement).disabled).toBe(true);
    expect(element.querySelector('erp-select .trigger')?.textContent).toContain('Inter');
    expect(radios().filter((option) => option.disabled).map((option) => option.textContent?.trim())).toEqual(['Regular', 'Medium']);
    expect(radios().find((option) => option.getAttribute('aria-checked') === 'true' && option.textContent?.trim() === 'Medium')).toBeDefined();

    await choose('Regular');
    expect(theme.fontWeight()).toBe('medium');

    await choose('Large');
    expect(theme.textScale()).toBe('large');
  });

  it('never says the text size is set by the organization: everybody keeps the choice of it', async () => {
    const { element } = await render({ values: { 'typography.weight': 'medium' }, defaults: { 'typography.weight': 'medium' }, locked: ['typography.weight'] });
    const size = [...element.querySelectorAll('erp-appearance-field')].find((field) => field.textContent?.includes('Text size'));

    expect(size?.textContent).not.toContain('Set by your organization');
    expect([...(size?.querySelectorAll<HTMLButtonElement>('[role="radio"]') ?? [])].every((option) => !option.disabled)).toBe(true);
  });

  it('goes back to the defaults for its own settings only', async () => {
    const { element } = await render({ own: { 'typography.scale': 'large', 'appearance.mode': 'dark' } });

    buttonByName(element, 'Reset to defaults').click();
    const request = await vi.waitFor(() => TestBed.inject(HttpTestingController).expectOne(PREFERENCES_URL));
    expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'dark' } });
    request.flush({ settings: request.request.body.settings });

    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Your typography settings were reset.']));
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, choose } = await render();
    await expectNoAxeViolations(element);

    await choose('Larger');
    await expectNoAxeViolations(element);
  });
});
