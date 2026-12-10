import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { ConfirmService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { NavbarPage } from './navbar';

describe('NavbarPage', () => {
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
    const fixture = TestBed.createComponent(NavbarPage);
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

  it('offers the style, the height and the position of the top bar, and shows what is in force now', async () => {
    const { element, radios } = await render({ own: { 'navbar.height': 'tall' } });

    expect(headingText(element)).toBe('Navbar');
    expect(radios().map((option) => option.textContent?.trim())).toEqual(['Glass', 'Solid', 'Compact', 'Default', 'Tall', 'Fixed', 'Scrolling']);
    expect(radios().filter((option) => option.getAttribute('aria-checked') === 'true').map((option) => option.textContent?.trim())).toEqual(['Glass', 'Tall', 'Fixed']);
  });

  it('changes the top bar of the whole application, live', async () => {
    const { choose, theme } = await render();

    await choose('Tall');
    expect(theme.navbar().height).toBe('tall');
    expect(document.documentElement.getAttribute('data-navbar-height')).toBe('tall');

    await choose('Solid');
    expect(document.documentElement.getAttribute('data-navbar-style')).toBe('solid');

    await choose('Scrolling');
    expect(document.documentElement.getAttribute('data-navbar-position')).toBe('scrolling');
  });

  it('shows the top bar as it is, in a window of its own, and follows what is chosen', async () => {
    const { element, choose } = await render();
    const preview = () => element.querySelector('erp-navbar-preview [role="group"]')?.getAttribute('aria-label');
    expect(preview()).toBe('Preview of the top bar: default, glass, stays in view');

    await choose('Compact');
    await choose('Scrolling');

    expect(preview()).toBe('Preview of the top bar: compact, glass, scrolls away');
  });

  it('keeps what was changed, and only that', async () => {
    const { element, choose } = await render();
    await choose('Solid');
    expect(textOf(element)).toContain('You have changes that are not saved yet.');

    buttonByName(element, 'Save').click();
    const request = await vi.waitFor(() => TestBed.inject(HttpTestingController).expectOne(PREFERENCES_URL));

    expect(request.request.body).toEqual({ settings: { 'navbar.style': 'solid' } });
    request.flush({ settings: request.request.body.settings });
  });

  it('shows what the organization has set switched off, with its value, and the rest free', async () => {
    const { element, radios, choose, theme } = await render({ values: { 'navbar.style': 'solid' }, defaults: { 'navbar.style': 'solid' }, locked: ['navbar.style'] });

    expect(textOf(element)).toContain('Set by your organization');
    expect(radios().filter((option) => option.disabled).map((option) => option.textContent?.trim())).toEqual(['Glass', 'Solid']);
    expect(radios().find((option) => option.getAttribute('aria-checked') === 'true')?.textContent?.trim()).toBe('Solid');

    await choose('Glass');
    expect(theme.navbar().style).toBe('solid');
    await choose('Compact');
    expect(theme.navbar().height).toBe('compact');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, choose } = await render();
    await expectNoAxeViolations(element);

    await choose('Scrolling');
    await expectNoAxeViolations(element);
  });
});
