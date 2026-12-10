import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { ConfirmService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { LayoutPage } from './layout';

describe('LayoutPage', () => {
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
    const fixture = TestBed.createComponent(LayoutPage);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    const radios = () => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
    /** The option called `name` of the setting called `setting`: "Raised" is one of two settings, "Default" one of three. */
    const choose = async (setting: string, name: string) => {
      const field = [...element.querySelectorAll('erp-appearance-field')].find((candidate) => candidate.querySelector('label')?.textContent?.trim() === setting);
      [...(field?.querySelectorAll<HTMLButtonElement>('[role="radio"]') ?? [])].find((option) => option.textContent?.trim() === name)?.click();
      await refresh();
    };
    return { sync, element, refresh, radios, choose, theme: TestBed.inject(ThemeService) };
  }

  it('offers every choice of the layout, and shows what is in force now', async () => {
    const { element, radios } = await render({ own: { 'layout.radius': 'round', 'layout.tableStyle': 'striped' } });

    expect(headingText(element)).toBe('Layout');
    expect(radios().map((option) => option.textContent?.trim())).toEqual([
      'Narrow', 'Default', 'Wide', 'Full',
      'Sharp', 'Default', 'Round',
      'Small', 'Default', 'Large',
      'Raised', 'Flat',
      'Raised', 'Flat',
      'Inset', 'Outlined',
      'Plain', 'Striped',
    ]);
    expect(radios().filter((option) => option.getAttribute('aria-checked') === 'true').map((option) => option.textContent?.trim())).toEqual(['Default', 'Round', 'Default', 'Raised', 'Raised', 'Inset', 'Striped']);
  });

  it('changes the look of the whole application, live, a setting at a time', async () => {
    const { choose, theme } = await render();

    await choose('Corners', 'Round');
    await choose('Cards', 'Flat');
    await choose('Buttons', 'Flat');
    await choose('Fields', 'Outlined');
    await choose('Tables', 'Striped');
    await choose('Icons', 'Large');
    await choose('Content width', 'Wide');

    const html = document.documentElement;
    expect(theme.layout()).toEqual({ contentWidth: 'wide', radius: 'round', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'large', fieldStyle: 'outlined' });
    expect(['data-radius', 'data-card-style', 'data-button-style', 'data-field-style', 'data-table-style', 'data-icon-size', 'data-content-width'].map((name) => html.getAttribute(name))).toEqual([
      'round', 'flat', 'flat', 'outlined', 'striped', 'large', 'wide',
    ]);
  });

  it('shows how wide the content gets, and a sample made of the real components', async () => {
    const { element, choose } = await render();
    expect(element.querySelector('erp-width-preview .note')?.textContent).toContain('fills the screen');

    await choose('Content width', 'Full');

    expect(element.querySelector('erp-width-preview .note')?.textContent).toContain('no limit');
    expect(element.querySelector('erp-appearance-sample erp-data-table')).not.toBeNull();
  });

  it('keeps what was changed, and only that', async () => {
    const { element, choose } = await render();
    await choose('Corners', 'Sharp');
    expect(textOf(element)).toContain('You have changes that are not saved yet.');

    buttonByName(element, 'Save').click();
    const request = await vi.waitFor(() => TestBed.inject(HttpTestingController).expectOne(PREFERENCES_URL));

    expect(request.request.body).toEqual({ settings: { 'layout.radius': 'sharp' } });
    request.flush({ settings: request.request.body.settings });
  });

  it('shows what the organization has set switched off, with its value, and the rest free', async () => {
    const { element, choose, theme } = await render({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' }, locked: ['layout.radius'] });
    expect(textOf(element)).toContain('Set by your organization');

    await choose('Corners', 'Sharp');
    expect(theme.layout().radius).toBe('round');
    await choose('Cards', 'Flat');
    expect(theme.layout().cardStyle).toBe('flat');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, choose } = await render();
    await expectNoAxeViolations(element);

    await choose('Tables', 'Striped');
    await expectNoAxeViolations(element);
  });
});
