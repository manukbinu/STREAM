import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { ConfirmService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { SidebarPage } from './sidebar';

describe('SidebarPage', () => {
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
    const fixture = TestBed.createComponent(SidebarPage);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    const radios = () => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
    const choose = async (name: string, within = 0) => {
      // "Glass" and "Solid" are only the style of the menu here; the names are told apart by the control they belong to.
      radios().filter((option) => option.textContent?.trim() === name)[within]?.click();
      await refresh();
    };
    return { sync, element, refresh, radios, choose, theme: TestBed.inject(ThemeService) };
  }

  it('offers the state, the side and the style of the menu, and shows what is in force now', async () => {
    const { element, radios } = await render({ own: { 'sidebar.state': 'collapsed' } });

    expect(headingText(element)).toBe('Sidebar');
    expect(radios().map((option) => option.textContent?.trim())).toEqual(['Expanded', 'Collapsed', 'Overlay', 'Start', 'End', 'Glass', 'Solid']);
    expect(radios().filter((option) => option.getAttribute('aria-checked') === 'true').map((option) => option.textContent?.trim())).toEqual(['Collapsed', 'Start', 'Glass']);
  });

  it('changes the menu of the whole application, live', async () => {
    const { choose, theme } = await render();

    await choose('Collapsed');
    expect(theme.sidebar().state).toBe('collapsed');
    expect(document.documentElement.getAttribute('data-sidebar-state')).toBe('collapsed');

    await choose('End');
    expect(document.documentElement.getAttribute('data-sidebar-position')).toBe('end');

    await choose('Solid');
    expect(document.documentElement.getAttribute('data-sidebar-style')).toBe('solid');
  });

  it('draws the menu as it is, in a window of its own, and follows what is chosen', async () => {
    const { element, choose } = await render();
    const preview = () => element.querySelector('erp-sidebar-preview [role="group"]')?.getAttribute('aria-label');
    expect(preview()).toBe('Preview of the menu: expanded, at the start, glass');

    await choose('Overlay');
    await choose('End');

    expect(preview()).toBe('Preview of the menu: overlay, at the end, glass');
  });

  it('keeps what was changed, and only that', async () => {
    const { element, choose } = await render();
    await choose('Collapsed');
    expect(textOf(element)).toContain('You have changes that are not saved yet.');

    buttonByName(element, 'Save').click();
    const request = await vi.waitFor(() => TestBed.inject(HttpTestingController).expectOne(PREFERENCES_URL));

    expect(request.request.body).toEqual({ settings: { 'sidebar.state': 'collapsed' } });
    request.flush({ settings: request.request.body.settings });
  });

  it('shows what the organization has set switched off, with its value, and the rest free', async () => {
    const { element, radios, choose, theme } = await render({ values: { 'sidebar.position': 'end' }, defaults: { 'sidebar.position': 'end' }, locked: ['sidebar.position'] });

    expect(textOf(element)).toContain('Set by your organization');
    expect(radios().filter((option) => option.disabled).map((option) => option.textContent?.trim())).toEqual(['Start', 'End']);

    await choose('Start');
    expect(theme.sidebar().position).toBe('end');
    await choose('Overlay');
    expect(theme.sidebar().state).toBe('overlay');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, choose } = await render();
    await expectNoAxeViolations(element);

    await choose('Overlay');
    await expectNoAxeViolations(element);
  });
});
